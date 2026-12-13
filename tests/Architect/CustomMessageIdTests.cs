using System.Runtime.CompilerServices;
using BaseLib.Abstracts;
using HarmonyLib;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using TheArchitect.TheArchitectCode.Multiplayer;

internal static class CustomMessageIdTests
{
    internal static void Run(Action<string, Action> test, Action<bool, string> check)
    {
        test("BaseLib message wrappers resolve through the unpatched native message id lookup", () =>
        {
            // The table as BaseLib leaves it: native messages only, wrappers mapped to 128/129 by a lookup patch.
            var natives = INetMessageSubtypes.All.ToList();
            var cache = (NetTypeCache<INetMessage>)RuntimeHelpers.GetUninitializedObject(typeof(NetTypeCache<INetMessage>));
            AccessTools.Field(cache.GetType(), "_idToType").SetValue(cache, natives.ToList());
            AccessTools.Field(cache.GetType(), "_typeToId").SetValue(cache, natives.Select((type, id) => (type, id))
                .ToDictionary(pair => pair.type, pair => pair.id));
            CustomMessageWrapper.WrapperMessageId = 128;
            CustomTargetedMessageWrapper.WrapperMessageId = 129;
            check(!cache.TryGetTypeFromId(128, out _), "Precondition: without BaseLib's patch, id 128 is unknown.");

            check(CustomMessageIds.Register(cache) == null, "The wrappers were not registered.");
            check(cache.TryGetTypeFromId(CustomMessageWrapper.WrapperMessageId, out var wrapper) &&
                wrapper == typeof(CustomMessageWrapper), "Received custom messages would still be dropped.");
            check(cache.TryGetTypeFromId(CustomTargetedMessageWrapper.WrapperMessageId, out var targeted) &&
                targeted == typeof(CustomTargetedMessageWrapper), "Received targeted messages would still be dropped.");
            check(cache.TypeToId(typeof(CustomMessageWrapper)) == CustomMessageWrapper.WrapperMessageId,
                "Senders and receivers must agree on the wrapper id.");
            check(natives.Select((type, id) => cache.TypeToId(type) == id).All(same => same),
                "Native message ids must not move.");
            check(CustomMessageIds.Register(cache) == null &&
                CustomMessageWrapper.WrapperMessageId == natives.Count, "Registration must be idempotent.");
        });
    }
}
