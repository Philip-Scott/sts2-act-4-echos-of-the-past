using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Enchantments;
using MegaCrit.Sts2.Core.Models.Exceptions;
using TheArchitect.TheArchitectCode.Lifecycle;

internal static class ModdedModelLookupIdentityTests
{
    internal static void Run(Action<string, Action> test, Action<bool, string> check)
    {
        test("Modded model lookup: run preloading resolves prefixed enchantments past an inlined ID", () =>
        {
            var models = (Dictionary<ModelId, AbstractModel>)AccessTools.Field(typeof(ModelDb), "_contentById")
                .GetValue(null)!;
            var idField = AccessTools.Field(typeof(AbstractModel), "<Id>k__BackingField");
            var lookup = AccessTools.Method(typeof(ModelDb), "Get", [typeof(Type)]);
            var enchantment = ModelDb.GetById<EnchantmentModel>(ModelDb.GetId(typeof(Glam)));
            var originalId = enchantment.Id;
            var registeredId = new ModelId(originalId.Category, "THEARCHITECT-GLAM");
            var harmony = new Harmony("TheArchitect.Tests.ModdedModelLookupIdentity");
            try
            {
                models.Remove(originalId);
                models.Add(registeredId, enchantment);
                idField.SetValue(enchantment, registeredId);
                // Tests run without BaseLib, matching the game once tiering inlines past its prefix patch.
                check(Missing(lookup), "The unpatched lookup requests the unprefixed ID.");

                harmony.CreateClassProcessor(typeof(ModdedModelLookupIdentity)).Patch();
                check(lookup.Invoke(null, [typeof(Glam)]) == enchantment,
                    "Run preloading resolves the enchantment through its registered ID.");
                check(ModelDb.GetByIdOrNull<EnchantmentModel>(originalId) == null,
                    "The fix must not introduce unprefixed aliases.");

                models.Remove(registeredId);
                check(Missing(lookup), "A removed model is still reported as missing.");
            }
            finally
            {
                harmony.UnpatchAll(harmony.Id);
                models.Remove(registeredId);
                idField.SetValue(enchantment, originalId);
                models[originalId] = enchantment;
            }
        });
    }

    private static bool Missing(MethodInfo lookup)
    {
        try
        {
            lookup.Invoke(null, [typeof(Glam)]);
            return false;
        }
        catch (TargetInvocationException error) when (error.InnerException is ModelNotFoundException)
        {
            return true;
        }
    }
}
