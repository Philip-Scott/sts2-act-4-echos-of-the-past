using System.Reflection.Emit;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;

namespace TheArchitect.TheArchitectCode.Lifecycle;

// v0.114 run preloading resolves every enchantment type through ModelDb.Get(Type). Once tiered, that
// lookup inlines vanilla ID generation past BaseLib's prefix patch, so starting or continuing a run
// after a few others throws for the mod's Calm and Wrath. Resolve registered identities instead.
[HarmonyPatch(typeof(ModelDb), "Get", [typeof(Type)])]
internal static class ModdedModelLookupIdentity
{
    private static Dictionary<Type, ModelId>? _registered;

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var native = AccessTools.Method(typeof(ModelDb), nameof(ModelDb.GetId), [typeof(Type)]);
        var replacement = AccessTools.Method(typeof(ModdedModelLookupIdentity), nameof(RegisteredId));
        var count = 0;
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(native))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = replacement;
                count++;
            }
            yield return instruction;
        }
        if (count != 1)
            throw new MissingMethodException("The native type lookup no longer generates one model ID.");
    }

    // Unregistered types keep the native ID, so the lookup still reports them as missing.
    internal static ModelId RegisteredId(Type type)
    {
        if (_registered?.TryGetValue(type, out var id) == true)
            return id;
        var registered = new Dictionary<Type, ModelId>();
        foreach (var model in ModelDb.All)
            registered.TryAdd(model.GetType(), model.Id);
        _registered = registered;
        return registered.TryGetValue(type, out id) ? id : ModelDb.GetId(type);
    }
}
