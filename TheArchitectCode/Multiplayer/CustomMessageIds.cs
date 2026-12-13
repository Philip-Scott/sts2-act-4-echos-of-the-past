using BaseLib.Abstracts;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;

namespace TheArchitect.TheArchitectCode.Multiplayer;

// BaseLib gives its message wrappers ids 128 and 129 and resolves them by patching MessageTypes.TryGetMessageType.
// Some sessions bypass that patch (and any patch on the receive path), so peers drop every mod message as
// "not a valid message ID". Appending the wrappers to the native id table lets the unpatched lookup find them.
[HarmonyPatch(typeof(MessageTypes), nameof(MessageTypes.Initialize))]
internal static class CustomMessageIds
{
    private static readonly Type[] Wrappers = [typeof(CustomMessageWrapper), typeof(CustomTargetedMessageWrapper)];

    // Runs after BaseLib's own postfix, which would otherwise reassign ids 128 and 129.
    [HarmonyPriority(Priority.Last)]
    private static void Postfix()
    {
        var result = AccessTools.Field(typeof(MessageTypes), "_cache")?.GetValue(null) is NetTypeCache<INetMessage> cache
            ? Register(cache)
            : "MessageTypes._cache changed";
        if (result == null)
            Log.Info($"[TheArchitect] Using native ids {CustomMessageWrapper.WrapperMessageId} and " +
                $"{CustomTargetedMessageWrapper.WrapperMessageId} for BaseLib message wrappers.");
        else
            Log.Warn($"[TheArchitect] {result}; mod messages rely on BaseLib's message id patch alone.");
    }

    // Returns null on success, otherwise why the ids were left to BaseLib.
    internal static string? Register(NetTypeCache<INetMessage> cache)
    {
        if (AccessTools.Field(cache.GetType(), "_idToType")?.GetValue(cache) is not List<Type> idToType ||
            AccessTools.Field(cache.GetType(), "_typeToId")?.GetValue(cache) is not Dictionary<Type, int> typeToId)
            return "NetTypeCache changed";
        if (idToType.Count(type => !Wrappers.Contains(type)) + Wrappers.Length > byte.MaxValue)
            return "Too many network message types";
        idToType.RemoveAll(Wrappers.Contains);
        idToType.AddRange(Wrappers);
        for (int id = 0; id < idToType.Count; id++)
            typeToId[idToType[id]] = id;
        CustomMessageWrapper.WrapperMessageId = (byte)typeToId[typeof(CustomMessageWrapper)];
        CustomTargetedMessageWrapper.WrapperMessageId = (byte)typeToId[typeof(CustomTargetedMessageWrapper)];
        return null;
    }
}
