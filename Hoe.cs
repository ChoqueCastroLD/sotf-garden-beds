using System.Collections;
using Endnight.Rendering;
using FMODUnity;
using HarmonyLib;
using RedLoader;
using Sons.Crafting;
using Sons.Inventory;
using Sons.Items.Core;
using Sons.Player;
using Sons.Weapon;
using SonsSdk;
using TheForest.Items.Inventory;
using TheForest.Utils;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GardenBeds;

public record Part(int Source, Vector3 Pos, Vector3 Rot, Vector3 Scale);

public static class Hoe
{
    public const int StoneId = 7410, SteelId = 7411;
    const int ClubId = 477, StickId = 392, RockId = 393, SlabId = 640, RopeId = 403, PickaxeId = 663, ShovelId = 485, WireId = 418, TapeId = 419, MeshId = 553;
    public const string PartName = "HoePart", HitboxName = "HoeHitbox", ModelName = "HoeModel";
    public static float InventoryScale = 0.72f;
    const float Reach = 3.2f;
    static readonly string[] Hidden = { "MultiToolShovelMesh", "MultiToolShovelHolderMesh" };

    public static readonly Dictionary<int, Part[]> Models = new()
    {
        [StoneId] = new Part[]
        {
            new(StickId, new(0, 0.04f, 0), new(-90, 0, 0), Vector3.one * 1.3f),
            new(SlabId, new(0, 0.385f, 0.1f), new(30, 0, 0), new(0.22f, 0.15f, 0.48f)),
            new(RopeId, new(0.004f, 0.465f, 0.005f), Vector3.zero, new(0.115f, 0.45f, 0.6f)),
            new(RopeId, new(0.004f, 0.395f, 0.005f), Vector3.zero, new(0.115f, 0.45f, 0.6f)),
        },
        [SteelId] = new Part[]
        {
            new(ShovelId, new(0, -0.02f, 0), new(-90, 0, 0), Vector3.one),
            new(PickaxeId, new(0.035f, 0.27f, 0), new(0, 90, 0), Vector3.one),
            new(TapeId, new(0.018f, 0.15f, 0), Vector3.zero, new(0.6f, 0.4f, 0.45f)),
            new(TapeId, new(0.018f, 0.36f, 0), Vector3.zero, new(0.6f, 0.4f, 0.45f)),
        },
    };

    public static readonly Dictionary<int, Vector3> Tips = new() { [StoneId] = new(0, 0.335f, 0.19f), [SteelId] = new(0, 0.44f, 0.16f) };

    static (string Title, string Text) Text(int id, string[] lang) => id == StoneId ? (lang[Lang.StoneTitle], lang[Lang.StoneText]) : (lang[Lang.SteelTitle], lang[Lang.SteelText]);

    static Transform _store;
    static int _tool;
    static float _armedAt = -1, _checkedAt = -1;

    public static void Register()
    {
        if (!ItemDatabaseManager._instance || ItemTools.IsItemRegistered(StoneId)) return;
        _store = new GameObject("GardenBedsPrefabs").transform;
        _store.gameObject.SetActive(false);
        Object.DontDestroyOnLoad(_store.gameObject);
        foreach (var id in Models.Keys)
        {
            var data = Object.Instantiate(ItemDatabaseManager.ItemById(ClubId));
            var name = Text(id, Lang.English).Title.Replace(" ", "");
            data.name = name + "ItemData";
            data._id = id;
            data._name = name;
            data._editorName = Text(id, Lang.English).Title;
            data._maxAmount = 1;
            data._type &= ~Sons.Items.Core.Types.Droppable;
            data._uiData._itemId = id;
            data._uiData._translationKey = null;
            data._heldPrefab = Held(data._heldPrefab, id, name);
            ItemTools.RegisterItem(data);
        }
        Name();
    }

    static void Name()
    {
        var lang = Lang.Current;
        foreach (var id in Models.Keys)
        {
            var (title, text) = Text(id, lang);
            var ui = ItemDatabaseManager.ItemById(id)._uiData;
            ui._title = ui._titlePlural = title;
            ui._description = text;
            foreach (var (key, value) in new[] { ("", title), ("_PLURAL", title), ("_DESC", text) }) LocalizationTools.ItemsTable.AddEntry($"I_{id}{key}", value);
        }
    }

    static Transform Held(Transform source, int id, string name)
    {
        var held = Object.Instantiate(source, _store);
        held.name = name + "Held";
        held.GetComponent<HeldItemIdentifier>()._itemId = id;
        var club = held.Find("Renderable");
        club.gameObject.SetActive(false);
        Compose(Container(held, club, 1), id, false);
        if (held.Find("ImpactPoint") is { } tip) tip.localPosition = Tips[id];
        return held;
    }

    static Transform Container(Transform parent, Transform like, float scale)
    {
        var t = new GameObject(ModelName).transform;
        t.SetParent(parent, false);
        t.localScale = Vector3.one * scale;
        t.gameObject.layer = (like ? like : parent).gameObject.layer;
        if (!like) return t;
        t.localPosition = like.localPosition;
        t.localRotation = like.localRotation;
        t.localScale = like.localScale * scale;
        return t;
    }

    public static void Compose(Transform model, int id, bool sheen)
    {
        for (var i = model.childCount - 1; i >= 0; i--) Object.DestroyImmediate(model.GetChild(i).gameObject);
        foreach (var p in Models[id])
        {
            var source = ItemDatabaseManager.ItemById(p.Source)._heldPrefab.GetComponentInChildren<ItemRenderable>(true);
            var part = Object.Instantiate(source.gameObject, _store).transform;
            part.name = PartName;
            part.gameObject.layer = model.gameObject.layer;
            var r = part.GetComponent<ItemRenderable>();
            r._itemId = id;
            r._createRenderableAsChild = true;
            r._applyLayerToRoot = r._applyLayerToChildren = true;
            r._useSheenMaterial = sheen;
            part.SetParent(model, false);
            part.localPosition = p.Pos;
            part.localEulerAngles = p.Rot;
            part.localScale = p.Scale;
            part.gameObject.SetActive(true);
        }
    }

    [HarmonyPatch(typeof(AssetReferenceRenderable), "OnLoadDone")]
    static class OnModel
    {
        static void Postfix(AssetReferenceRenderable __instance)
        {
            var name = __instance.name;
            if (name != PartName && name != HitboxName) return;
            var keep = __instance.transform.Find(ModelName);
            foreach (var r in __instance.GetComponentsInChildren<Renderer>(true))
                if (name == HitboxName ? !keep || !r.transform.IsChildOf(keep) : Array.IndexOf(Hidden, r.name) >= 0) r.forceRenderingOff = true;
            if (name == PartName)
                foreach (var c in __instance.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
        }
    }

    public static void Init()
    {
        Register();
        if (World.Ds || !LocalPlayer.Inventory) return;
        Name();
        Props(LocalPlayer.Inventory.InventoryProps);
        Group(StoneId, new Vector3(0, 0.02f, -0.12f));
        Group(SteelId, new Vector3(0, 0.04f, -0.24f));
        Recipes();
    }

    static void Props(InventoryProps props)
    {
        if (!props) return;
        var all = props._propDefinitions.ToArray();
        foreach (var id in Models.Keys)
            if (!all.Any(d => d._itemId == id))
                props._propDefinitions.Add(new InventoryProps.PropDefinition { _heldLocator = all.First(d => d._itemId == ClubId)._heldLocator, _itemId = id });
    }

    [HarmonyPatch(typeof(Sons.Multiplayer.Client.CoopPlayerRemoteSetup), nameof(Sons.Multiplayer.Client.CoopPlayerRemoteSetup.AddHeldItem))]
    static class RemotePatch
    {
        static void Prefix(Sons.Multiplayer.Client.CoopPlayerRemoteSetup __instance) => Props(__instance._inventoryProps);
    }

    static void Group(int id, Vector3 offset)
    {
        if (ItemTools.GetInventoryLayoutItemGroup(id) || ItemTools.GetInventoryLayoutItemGroup(ClubId) is not { } club) return;
        var group = Copy(club.gameObject, g =>
        {
            g.transform.localPosition += offset;
            var layout = g.GetComponent<InventoryLayoutItemGroup>();
            layout._itemId = id;
            layout._itemData = ItemDatabaseManager.ItemById(id);
            layout._startDisabled = false;
            Dress(g.transform, id);
        });
        group.name = id + "LayoutGroup";
        group.SetActive(true);
    }

    static void Dress(Transform root, int id)
    {
        foreach (var r in root.GetComponentsInChildren<ItemRenderable>(true))
        {
            if (r.name == PartName) continue;
            r._itemId = id;
            r.name = HitboxName;
            r._createRenderableAsChild = true;
            Compose(Container(r.transform, null, InventoryScale), id, r._useSheenMaterial);
        }
    }

    static GameObject Copy(GameObject source, Action<GameObject> setup)
    {
        var active = source.activeSelf;
        source.SetActive(false);
        var copy = Object.Instantiate(source, source.transform.parent);
        source.SetActive(active);
        setup(copy);
        copy.SetActive(active);
        return copy;
    }

    static void Recipes()
    {
        var recipes = GameState.CraftingSystem._recipeDatabase._recipes.ToArray();
        bool Known(int id) => recipes.Any(r => r._resultingItems.Count > 0 && r._resultingItems[0].Id == id);
        if (!Known(StoneId))
            new ItemTools.RecipeBuilder().AddIngredient(StickId, 2).AddIngredient(RockId, 1).AddIngredient(RopeId, 1).AddResult(StoneId).Animation(ItemTools.CraftAnimations.CraftedAxe).BuildAndAdd();
        if (!Known(SteelId))
            new ItemTools.RecipeBuilder().AddIngredient(MeshId, 1).AddIngredient(WireId, 2).AddIngredient(TapeId, 2).AddResult(SteelId).Animation(ItemTools.CraftAnimations.CraftedClub).BuildAndAdd();
        foreach (var id in Models.Keys)
        {
            if (ItemTools.GetCraftingResultLayoutItemGroup(id) || ItemTools.GetCraftingResultLayoutItemGroup(ClubId) is not { } club) continue;
            var name = Text(id, Lang.English).Title.Replace(" ", "");
            var result = Copy(club.gameObject, g =>
            {
                g.GetComponent<CraftingResultLayoutItemGroup>()._itemId = id;
                foreach (var tag in g.GetComponentsInChildren<ItemLocatorTag>(true))
                {
                    tag._itemId = id;
                    tag._name = name;
                }
                Dress(g.transform, id);
            });
            result.name = name + "LayoutGroup";
            result.SetActive(true);
        }
    }

    static int Tool(Component c) =>
        c && LocalPlayer.Transform && c.GetComponent<HeldItemIdentifier>() is { } h && Models.ContainsKey(h._itemId) && c.transform.IsChildOf(LocalPlayer.Transform) ? h._itemId : 0;

    [HarmonyPatch(typeof(Construction.StructureDestructionManager), nameof(Construction.StructureDestructionManager.Damage))]
    static class KeepFrame
    {
        static bool Prefix(Transform attackSourceTr) => !attackSourceTr || attackSourceTr.GetComponentInParent<HeldItemIdentifier>() is not { } h || !Models.ContainsKey(h._itemId);
    }

    static readonly int HeldTag = Animator.StringToHash("held");
    static readonly Dictionary<IntPtr, bool> Hoes = new();

    public static void Clear()
    {
        Hoes.Clear();
        _kept = null;
    }

    // The game forgets a mod item that was in the hands when the game was saved: which hoes you had, and the one in
    // your hands, are kept in your own save too and given back once the world is loaded.
    public class Kept
    {
        public int Stone, Steel, Held;
    }

    static Kept _kept;

    public class Saver : ICustomSaveable<Kept>
    {
        public string Name => "GardenBedsHoe";
        public bool IncludeInPlayerSave => true;

        public Kept Save()
        {
            var inv = LocalPlayer.Inventory;
            if (World.Ds || !inv) return new Kept();
            var held = inv.RightHandItem?._itemID ?? 0;
            return new Kept { Stone = inv.AmountOf(StoneId), Steel = inv.AmountOf(SteelId), Held = Models.ContainsKey(held) ? held : 0 };
        }

        public void Load(Kept data) => _kept = data;
    }

    public static void Restore()
    {
        var k = _kept;
        _kept = null;
        var inv = LocalPlayer.Inventory;
        if (k == null || World.Ds || !inv) return;
        foreach (var (id, had) in new[] { (StoneId, k.Stone), (SteelId, k.Steel) })
            if (had > 0 && inv.AmountOf(id) <= 0) inv.AddItem(id, 1, true, false, null);
        if (k.Held > 0 && inv.AmountOf(k.Held) > 0 && (inv.RightHandItem?._itemID ?? 0) != k.Held) inv.TryEquip(k.Held, false, false, false);
    }

    [HarmonyPatch(typeof(ClubWeaponController), nameof(ClubWeaponController.IsItemIdle))]
    static class Idle
    {
        static void Postfix(ClubWeaponController __instance, ref bool __result)
        {
            if (__result) return;
            if (!Hoes.TryGetValue(__instance.Pointer, out var hoe)) Hoes[__instance.Pointer] = hoe = Tool(__instance) != 0;
            if (!hoe || __instance._attackActive || __instance.DoingGroundAttack() || !__instance.CanStashFullBody()) return;
            if (LocalPlayer.AnimControl && LocalPlayer.AnimControl._playerUpperBodyState.tagHash == HeldTag) __result = true;
        }
    }

    [HarmonyPatch(typeof(GenericMeleeWeaponController), nameof(GenericMeleeWeaponController.ShouldGroundAttack))]
    static class Aim
    {
        static void Postfix(GenericMeleeWeaponController __instance, ref bool __result)
        {
            var id = Tool(__instance);
            if (id == 0 || __instance.DoingGroundAttack() && !__instance.IsAttackHeld()) return;
            if (id != _tool || Time.time - _checkedAt > 0.25f) Check(id);
            if (_armedAt >= 0) __result = true;
        }

        static void Check(int id)
        {
            (_tool, _checkedAt, _armedAt) = (id, Time.time, -1);
            if (Target() is not { } at) return;
            var cells = Beds.Row(at, Facing(), 1, out var yaw);
            if (Soil.Near(cells[0], 0.45f) != null || Beds.Free(cells[0], yaw)) _armedAt = Time.time;
        }
    }

    static Vector3 Facing() => Vector3.ProjectOnPlane(LocalPlayer.Transform.forward, Vector3.up).normalized;

    static Vector3? Target()
    {
        var cam = LocalPlayer.MainCamTr;
        if (!cam || !Physics.Raycast(cam.position, cam.forward, out var hit, Reach, ~0, QueryTriggerInteraction.Ignore)) return null;
        return hit.collider.TryCast<TerrainCollider>() || Soil.Near(hit.point, 0.6f) != null ? hit.point : null;
    }

    [HarmonyPatch(typeof(GenericMeleeWeaponController), nameof(GenericMeleeWeaponController.DoGroundAttack))]
    static class Swing
    {
        static void Postfix(GenericMeleeWeaponController __instance)
        {
            if (_armedAt < 0 || Time.time - _armedAt > 0.5f || Tool(__instance) != _tool) return;
            Strike(__instance, _tool).RunCoro();
        }
    }

    static IEnumerator Strike(GenericMeleeWeaponController c, int id)
    {
        var tip = c.transform.Find("ImpactPoint");
        var start = Time.time;
        while (true)
        {
            yield return null;
            var t = Time.time - start;
            if (!c || !tip || t > 0.1f && !c.DoingGroundAttack()) yield break;
            if (t > 0.45f && tip.position.y < Beds.Ground(tip.position) + 0.15f || t > 0.65f) break;
        }
        var at = tip.position;
        at.y = Beds.Ground(at);
        ImpactEffectManager.SpawnSurfaceImpactObject(ImpactEffectManager.ParticleType.Dirt, at, Quaternion.LookRotation(Vector3.up), Vector3.zero, true);
        if (FMOD_StudioSystem.TryGetInstance(out var fmod, false))
            fmod.PlayOneShot(id == SteelId ? "event:/combat/weapons/stick/stick_upgraded_dirt" : "event:/combat/weapons/stick/stick_dirt", at, null);
        var aim = Target() ?? at;
        var cells = Beds.Row(aim, Facing(), id == SteelId ? 3 : 1, out var yaw);
        Beds.Work(cells, yaw);
    }
}
