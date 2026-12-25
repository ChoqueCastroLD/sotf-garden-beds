using System.Collections;
using Bolt;
using Endnight.Rendering;
using FMODUnity;
using HarmonyLib;
using RedLoader;
using Sons.Crafting.Structures;
using Sons.Gameplay.GrabBag;
using Sons.Gui.Input;
using Sons.Input;
using Sons.Inventory;
using Sons.Items.Core;
using Sons.Weapon;
using SonsSdk;
using SonsSdk.Building;
using TheForest.Player.Actions;
using TheForest.Utils;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace GardenBeds;

public class Bin
{
    public Transform Root, Lid;
    public Renderer Heap;
    public Vector3 HeapScale;
    public float Fill, Heat, Done, Ready, Angle = -1, HeapBase;
    public int Size;
    // Has this world's saved state (a bin on a raft the saved spot no longer finds: see Bins.Restore).
    public bool Claimed;
    Vector3 _pos;
    float _yaw;
    // Where it stands now (a raft carries it along), or where it stood last.
    public Vector3 Pos { get { if (Root) _pos = Root.position; return _pos; } set => _pos = value; }
    public float Yaw { get { if (Root) _yaw = Root.eulerAngles.y; return _yaw; } set => _yaw = value; }
    public int Cap => Bins.Caps[Size];
    public Vector3 Top => Root.position + Root.up * (Bins.Tops[Size] + 0.2f);
}

public static class Bins
{
    public const int MediumId = 7410750, LargeId = 7410752, PotCap = 50, StickId = 392, PlankId = 577;
    public static readonly int[] Caps = { 100, 200 };
    public static readonly float[] Tops = { 0.86f, 0.98f };
    static readonly float[] Hours = { 12, 18 }, Inner = { 0.82f, 1.08f }, Tall = { 0.72f, 0.84f }, Half = { 0.58f, 0.72f };
    const float OpenAngle = 118;
    const string Prefix = "GardenBedsCompost", PageTitle = "BLUEPRINT_PAGE_COMPOST_BINS";
    const string Thud = "event:/player/build/place_item_on_rack";
    public const string Dirt = "event:/combat/weapons/stick/stick_dirt";
    static readonly int[] Cats = { 2, 3, 4, 8, 9, 14 };
    static readonly List<Bin> All = new();
    static readonly List<float[]> Pending = new();
    static readonly Dictionary<string, Transform> Ui = new();
    public static readonly Dictionary<int, (int Pts, float Slow)> Value = Values();

    static ScrewStructureRegistration[] _regs;
    static Texture2D _page;
    static Texture _leaf;
    static (Mesh Mesh, Material Mat, int Layer) _stick, _plank, _dirt;
    public static (Mesh Mesh, Material Mat, int Layer) ClumpMesh => _dirt;
    static ReceiveItemsInteractionTrigger _trigger;
    static GiveItemsController _gic;
    static Bin _open;
    static MaterialPropertyBlock _block;
    static float _next;
    static bool _restoring;

    static Dictionary<int, (int, float)> Values()
    {
        var d = new Dictionary<int, (int, float)>();
        void Add(int pts, float slow, IEnumerable<int> ids) { foreach (var i in ids) d[i] = (pts, slow); }
        Add(3, 1.3f, new[] { 484 });
        Add(4, 1.4f, Enumerable.Range(596, 11).Concat(new[] { 724, 725 }));
        Add(5, 1f, new[] { 449, 450, 451, 452, 453, 454, 465 });
        Add(4, 0.8f, new[] { 445, 446, 447, 448, 594, 595 });
        Add(5, 0.9f, new[] { 397, 398, 399, 400 });
        Add(12, 0.7f, new[] { 433, 436, 7401, 7402, 7403, 7404 });
        Add(20, 0.7f, new[] { 480, 481 });
        Add(20, 0.8f, new[] { 482 });
        Add(12, 0.9f, new[] { 642, 643, 644, 646, 647, 648, 650, 651, 652, 715, 729 });
        Add(6, 0.8f, new[] { 401 });
        Add(6, 1.2f, new[] { 466 });
        Add(8, 1.8f, new[] { 405 });
        Add(10, 1.8f, new[] { 430 });
        return d;
    }


    static StructureRecipe Recipe(int id) => CustomBlueprintManager.GetProcessedRecipes().FirstOrDefault(r => r._id == id);

    static (Mesh, Material, int) Source(int recipe, string mesh)
    {
        if (!StructureCraftingSystem.TryGetInstance(out var sys) || !sys._recipeDatabase.TryGetRecipeById(recipe, out var r) || !r._builtPrefab) return default;
        foreach (var f in r._builtPrefab.GetComponentsInChildren<MeshFilter>(true))
            if (f.sharedMesh && f.sharedMesh.name == mesh && f.GetComponent<MeshRenderer>() is { } mr) return (f.sharedMesh, mr.sharedMaterial, f.gameObject.layer);
        return default;
    }

    public static void Register()
    {
        try
        {
            if (!StructureCraftingSystem.TryGetInstance(out _)) return;
            AccessTools.Method(typeof(CustomBlueprintManager), "InitializePrefabs")?.Invoke(null, null);
            if (_regs == null)
            {
                _stick = Source(40, "BranchABMesh");
                _dirt = Source(40, "DirtPileAMeshLOD2");
                _plank = Source(106, "LogPlankHalfAMesh_LOD0");
                if (!_stick.Mesh || !_dirt.Mesh || !_plank.Mesh) return;
                _leaf = Leaf();
                _regs = new[] { new ScrewStructureRegistration(Model(0), MediumId, "MediumCompostBinRecipe"), new ScrewStructureRegistration(Model(1), LargeId, "LargeCompostBinRecipe") };
                CustomBlueprintManager.OnCraftingNodeCreated.Subscribe(OnNode);
                if (!World.Ds)
                {
                    _page = AssetLoaders.LoadTextureFromAssembly(typeof(Bins).Assembly, "Resources.CompostPage.png");
                    _page.hideFlags = HideFlags.HideAndDontSave;
                }
            }
            foreach (var r in _regs) CustomBlueprintManager.SetupObjectAsCraftingNode(r);
            var recipes = new[] { Recipe(MediumId), Recipe(LargeId) };
            for (var i = 0; i < 2; i++) Built(recipes[i], i);
            for (var i = 0; i < 2; i++) Templates.Hide(_regs[i].prefab, recipes[i]._structureNodePrefab, recipes[i]._builtPrefab);
            for (var i = 0; i < 2; i++) Link(recipes[i] ? recipes[i]._builtPrefab : null);
            // (Nobody reads the blueprint book on a dedicated server.)
            if (!World.Ds) Page(recipes);
        }
        catch (Exception e)
        {
            RLog.Error("[GardenBeds] compost bins " + e);
        }
    }

    static Texture Leaf()
    {
        if (!StructureCraftingSystem.TryGetInstance(out var sys) || !sys._recipeDatabase.TryGetRecipeById(40, out var r) || !r._builtPrefab) return null;
        return r._builtPrefab.GetComponentInChildren<LinkUiElement>(true)?._texture;
    }

    static GameObject Model(int size)
    {
        var root = new GameObject(Prefix + (size == 0 ? MediumId : LargeId));
        var t = root.transform;
        var lid = new GameObject("Lid").transform;
        lid.SetParent(t, false);
        var up = Vector3.up;
        if (size == 0)
        {
            foreach (var c in Corners(0.46f)) Beam(t, _stick, c, c + up * 0.86f, 0.08f, 0.08f, StickId, Vector3.forward);
            foreach (var y in new[] { 0.16f, 0.42f, 0.68f })
                foreach (var s in new[] { 1, -1 })
                {
                    Beam(t, _stick, new(-0.58f, y, 0.54f * s), new(0.58f, y, 0.54f * s), 0.07f, 0.07f, StickId, up);
                    Beam(t, _stick, new(0.54f * s, y + 0.07f, -0.58f), new(0.54f * s, y + 0.07f, 0.58f), 0.07f, 0.07f, StickId, up);
                }
            lid.localPosition = new(0, 0.86f, 0.54f);
            foreach (var z in new[] { -0.18f, -0.94f }) Beam(lid, _stick, new(-0.52f, 0.035f, z), new(0.52f, 0.035f, z), 0.07f, 0.07f, StickId, up);
            for (var i = 0; i < 8; i++) Beam(lid, _stick, new(-0.42f + i * 0.12f, 0.1f, 0.02f), new(-0.42f + i * 0.12f, 0.1f, -1.12f), 0.07f, 0.07f, StickId, up);
        }
        else
        {
            foreach (var c in Corners(0.56f)) Beam(t, _stick, c, c + up * 0.98f, 0.08f, 0.08f, StickId, Vector3.forward);
            foreach (var y in new[] { 0.24f, 0.69f })
                foreach (var s in new[] { 1, -1 })
                {
                    Beam(t, _plank, new(-0.71f, y, 0.66f * s), new(0.71f, y, 0.66f * s), 0.42f, 0.1f, PlankId, Vector3.forward * s);
                    Beam(t, _plank, new(0.66f * s, y, -0.61f), new(0.66f * s, y, 0.61f), 0.42f, 0.1f, PlankId, Vector3.right * s);
                }
            lid.localPosition = new(0, 0.98f, 0.71f);
            foreach (var z in new[] { -0.22f, -1.2f }) Beam(lid, _stick, new(-0.68f, 0.035f, z), new(0.68f, 0.035f, z), 0.07f, 0.07f, StickId, up);
            foreach (var x in new[] { -0.47f, 0f, 0.47f }) Beam(lid, _plank, new(x, 0.11f, 0.02f), new(x, 0.11f, -1.44f), 0.46f, 0.08f, PlankId, up);
        }
        lid.localEulerAngles = new(OpenAngle, 0, 0);
        root.DontDestroyOnLoad().HideAndDontSave();
        return root;
    }

    static IEnumerable<Vector3> Corners(float r) => new[] { new Vector3(r, 0, r), new Vector3(-r, 0, r), new Vector3(r, 0, -r), new Vector3(-r, 0, -r) };

    static Transform Beam(Transform parent, (Mesh Mesh, Material Mat, int Layer) src, Vector3 a, Vector3 b, float width, float thick, int item, Vector3 up)
    {
        var go = new GameObject("Part");
        go.layer = src.Layer;
        var t = go.transform;
        t.SetParent(parent, false);
        var size = src.Mesh.bounds.size;
        var rot = Quaternion.LookRotation(b - a, up);
        var scale = new Vector3(width / size.x, thick / size.y, Vector3.Distance(a, b) / size.z);
        t.localRotation = rot;
        t.localScale = scale;
        t.localPosition = (a + b) / 2 - rot * Vector3.Scale(src.Mesh.bounds.center, scale);
        go.AddComponent<MeshFilter>().sharedMesh = src.Mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = src.Mat;
        var ing = go.AddComponent<StructureCraftingNodeIngredient>();
        ing.OnValidate();
        ing._itemId = item;
        ing._requiresAllPreviousIngredients = true;
        return t;
    }

    static void Built(StructureRecipe recipe, int size)
    {
        if (!recipe) return;
        recipe._alignToSurface = false;
        var built = recipe._builtPrefab;
        Pin(built);
        if (built.GetComponent<BoxCollider>() is { } box)
        {
            box.center = new Vector3(0, Tops[size] / 2, 0);
            box.size = new Vector3(Half[size] * 2, Tops[size], Half[size] * 2);
        }
        if (built.GetComponent<ScrewStructureDestruction>() is { } d)
        {
            d._structureHp = d._currentHp = size == 0 ? 40 : 90;
            d._impactParticleType = Sons.VFX.ParticleTypes.HitWood;
        }
    }

    // Built on a raft it goes along with it, like the game's own chairs (same network state, same linker): the linker
    // puts it under the raft, and the raft no longer runs into it. (The SDK leaves the linker out. Added once the
    // template is under the switched-off holder, so it never wakes up on the template itself.)
    static void Link(GameObject built)
    {
        if (built && !built.GetComponent<Construction.ScrewStructureBuiltLinker>()) built.AddComponent<Construction.ScrewStructureBuiltLinker>();
    }

    static void Page(StructureRecipe[] recipes)
    {
        if (recipes.Any(r => !r)) return;
        var lang = Lang.Current;
        LocalizationTools.ItemsTable.AddEntry(PageTitle, lang[Lang.Page]);
        var pages = ItemTools.GetHeldPrefab(ItemTools.Identifiers.BlueprintBook).GetComponent<BlueprintBookController>()._pages._pages;
        var found = false;
        for (var i = 0; i < pages.Count; i++)
            if (pages[i]._topRecipe == recipes[0]) found = true;
        if (!found)
        {
            CustomBlueprintManager.CreateBookPage(recipes[0], recipes[1], _page);
            pages[pages.Count - 1]._pageTitleLocalizationId = PageTitle;
        }
        var names = new[] { lang[Lang.Medium], lang[Lang.Large] };
        for (var i = 0; i < 2; i++)
            if (!string.IsNullOrEmpty(recipes[i]._localizationId))
                LocalizationTools.ItemsTable.AddEntry(recipes[i]._localizationId, names[i]);

    }

    static void OnNode(StructureCraftingNode node)
    {
        if (!node._recipe || node._recipe._id is not (MediumId or LargeId)) return;
        Pin(node.gameObject);
        var root = node.transform;
        var bounds = new Bounds(root.position, Vector3.zero);
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            bounds.Encapsulate(r.bounds);
            r.gameObject.AddComponent<StructureGhostSwapper>().Enable(false);
        }
        var box = node.GetComponent<BoxCollider>();
        if (!box) return;
        box.center = bounds.center - root.position;
        box.size = bounds.size;
        var locator = root.Find("StructureInteractionObjects/UiLocator");
        if (locator) locator.localPosition = box.center;
    }

    static readonly List<Il2CppSystem.Object> Kept = new();

    static void Pin(GameObject go)
    {
        if (go.GetComponent<UnityUtils.PrefabComponentEnabler>() is { } e && e.ComponentsToEnable.Get() is { } list) Kept.Add(list);
    }

    static bool IsOurs(int id) => id is >= MediumId - 1 and <= LargeId;

    [HarmonyPatch(typeof(ScrewStructureManager), "Sons_Save_ISaveGameSerializer_Sons_Crafting_Structures_ScrewStructureManager_ScrewStructuresData__OnDeserialize")]
    static class OnLoadStructures
    {
        static void Prefix() => Register();
    }

    [HarmonyPatch(typeof(PrefabDatabase), nameof(PrefabDatabase.Find))]
    static class OnFind
    {
        static void Prefix(PrefabId id)
        {
            if (_regs == null && IsOurs(id.Value)) Register();
        }
    }

    [HarmonyPatch(typeof(ScrewStructureDestruction), nameof(ScrewStructureDestruction.Awake))]
    static class OnBuilt
    {
        static void Postfix(ScrewStructureDestruction __instance)
        {
            var go = __instance.gameObject;
            if (go.name.StartsWith(Prefix)) Track(__instance.transform).RunCoro();
        }
    }

    static IEnumerator Track(Transform root)
    {
        yield return null;
        if (!root || root.gameObject.scene.name == "DontDestroyOnLoad" && !(root.GetComponent<BoltEntity>() is { } e && e.isAttached) || root.name.Contains("CraftingNode") || All.Exists(b => b.Root == root)) yield break;
        var b = new Bin { Root = root, Size = root.name.StartsWith(Prefix + LargeId) ? 1 : 0, Pos = root.position, Yaw = root.eulerAngles.y, Lid = root.Find("Lid") };
        var heap = new GameObject("Heap") { layer = _dirt.Layer };
        heap.transform.SetParent(root, false);
        heap.AddComponent<MeshFilter>().sharedMesh = _dirt.Mesh;
        b.Heap = heap.AddComponent<MeshRenderer>();
        b.Heap.sharedMaterial = _dirt.Mat;
        var size = _dirt.Mesh.bounds.size;
        b.HeapScale = new Vector3(Inner[b.Size] / size.x, Tall[b.Size] / size.y, Inner[b.Size] / size.z);
        b.HeapBase = _dirt.Mesh.bounds.min.y;
        var i = Pending.FindIndex(p => Soil.Flat(new Vector3(p[0], 0, p[2]) - b.Pos) < 0.09f);
        if (i >= 0)
        {
            Set(b, Pending[i]);
            Pending.RemoveAt(i);
            b.Claimed = true;
        }
        All.Add(b);
        Show(b);
    }

    static void Set(Bin b, float[] s)
    {
        if (s.Length < 9) return;
        (b.Fill, b.Heat, b.Done, b.Ready) = (s[5], s[6], s[7], s[8]);
    }

    static Bin Near(Vector3 at, float reach)
    {
        Bin best = null;
        var min = reach * reach;
        foreach (var b in All)
        {
            if (!b.Root) continue;
            var d = Soil.Flat(b.Pos - at);
            if (d < min) (min, best) = (d, b);
        }
        return best;
    }

    public static void Clear()
    {
        All.Clear();
        Pending.Clear();
        foreach (var u in Ui.Values) if (u) Object.Destroy(u.gameObject);
        Ui.Clear();
        _open = null;
        _restoring = false;
    }

    public static void Tick()
    {
        if (All.Count == 0 && Ui.Count == 0) return;
        if (Time.time >= _next)
        {
            _next = Time.time + 2;
            All.RemoveAll(b => !b.Root);
            Upkeep();
        }
        if (!World.Ds) Interact();
    }

    static void Upkeep()
    {
        if (BoltNetwork.isClient || !World.Ready) return;
        var now = Soil.Now;
        var changed = new List<Bin>();
        foreach (var b in All)
            if (b.Done > 0 && now >= b.Done)
            {
                (b.Ready, b.Fill, b.Heat, b.Done) = (b.Cap, 0, 0, 0);
                Show(b);
                changed.Add(b);
            }
        Net.Event.Share(changed);
    }

    static void Show(Bin b)
    {
        if (!b.Root) return;
        var k = b.Ready > 0 ? b.Ready / b.Cap : b.Done > 0 ? 1 : b.Fill / b.Cap;
        var heap = b.Heap.transform;
        b.Heap.gameObject.SetActive(k > 0.005f);
        var s = b.HeapScale;
        heap.localScale = new Vector3(s.x * Mathf.Lerp(0.8f, 1, k), s.y * Mathf.Lerp(0.12f, 1, k), s.z * Mathf.Lerp(0.8f, 1, k));
        heap.localPosition = new Vector3(0, 0.04f - b.HeapBase * heap.localScale.y, 0);
        var c = _dirt.Mat.GetColor("_BaseColor");
        c = b.Ready > 0 ? new Color(c.r * 0.5f, c.g * 0.42f, c.b * 0.36f, c.a) : new Color(c.r * 0.95f, c.g * 1.02f, c.b * 0.7f, c.a);
        _block ??= new MaterialPropertyBlock();
        b.Heap.GetPropertyBlock(_block);
        _block.SetColor("_BaseColor", c);
        b.Heap.SetPropertyBlock(_block);
        var target = b.Done > 0 ? 0 : OpenAngle;
        if (!b.Lid || Mathf.Approximately(b.Angle, target)) return;
        if (b.Angle < 0) Lid(b, target);
        else Swing(b, target).RunCoro();
    }

    static void Lid(Bin b, float angle)
    {
        b.Angle = angle;
        if (b.Lid) b.Lid.localEulerAngles = new Vector3(angle, 0, 0);
    }

    static IEnumerator Swing(Bin b, float target)
    {
        var from = b.Angle;
        b.Angle = target;
        for (var t = 0f; t < 1 && b.Lid; t += Time.deltaTime / 0.9f)
        {
            var e = t * t * (3 - 2 * t);
            b.Lid.localEulerAngles = new Vector3(Mathf.Lerp(from, target, e), 0, 0);
            yield return null;
        }
        if (!b.Lid) yield break;
        Lid(b, target);
        Sound(Thud, b.Top);
    }

    // Nobody hears or sees anything on a dedicated server.
    public static FMOD.Studio.EventInstance Sound(string path, Vector3 at) => !World.Ds && FMOD_StudioSystem.TryGetInstance(out var fmod, false) ? fmod.PlayOneShot(path, at, null) : default;

    public static void Puff(Vector3 at, bool net = true)
    {
        if (!World.Ds) ImpactEffectManager.SpawnSurfaceImpactObject(ImpactEffectManager.ParticleType.Dirt, at, Quaternion.LookRotation(Vector3.up), Vector3.zero, net);
    }

    static Vector3 HeapTop(Bin b) => b.Heap && b.Heap.gameObject.activeSelf ? b.Heap.bounds.center + Vector3.up * b.Heap.bounds.extents.y : b.Root.position + Vector3.up * 0.1f;

    static bool Giving => _gic && _trigger && _gic.InteractionInProcess && _gic.Target == _trigger.transform;

    static void Interact()
    {
        Bin target = null;
        var cam = LocalPlayer.MainCamTr;
        if (cam && LocalPlayer.IsInWorld && !LocalPlayer.IsInMidAction && !Giving && Near(cam.position, 3.5f) is { } near
            && Physics.Raycast(cam.position, cam.forward, out var hit, 3.5f, ~0, QueryTriggerInteraction.Ignore) && hit.collider.transform.IsChildOf(near.Root))
            target = near;
        string id = null;
        Texture icon = null;
        Action act = null;
        if (target is { Ready: > 0 })
        {
            icon = ItemDatabaseManager.ItemById(Pot.Id)?._uiData?._icon;
            var can = Pot.CanTake();
            id = can ? "screen.take" : "screen.iconOnly";
            if (can) act = () => Take(target);
        }
        else if (target is { Done: <= 0 })
        {
            id = "screen.take";
            icon = _leaf;
            act = () => Open(target);
        }
        foreach (var (key, ui) in Ui)
            if (ui && key != id && ui.gameObject.activeSelf) ui.gameObject.SetActive(false);
        if (id == null) return;
        if (!Ui.TryGetValue(id, out var u) || !u) Ui[id] = u = SonsUiTools.CreateLinkUi(null, id, 4f, true);
        var l = u.GetComponent<LinkUiElement>();
        if (l._texture != icon)
        {
            u.gameObject.SetActive(false);
            l.SetApplyTexture(icon != null);
            l.SetTexture(icon);
        }
        u.position = target.Top;
        if (!u.gameObject.activeSelf) u.gameObject.SetActive(true);
        var input = InputSystem.InputMapping.@default;
        if (act != null && !LocalPlayer.IsInMidAction && input.Take.WasPerformedThisFrame()) act();
    }

    static void Open(Bin b)
    {
        if (!_trigger)
        {
            var src = GameObject.Find("LocalPlayer/ControllerObjects/ReceiveItemsInteractionTrigger");
            _gic = GameObject.Find("LocalPlayer/ControllerObjects/SpecialActions")?.GetComponent<GiveItemsController>();
            if (!src || !_gic) return;
            src.SetActive(false);
            var go = Object.Instantiate(src);
            src.SetActive(true);
            go.name = Prefix + "Trigger";
            Object.Destroy(go.GetComponent<Collider>());
            _trigger = go.GetComponent<ReceiveItemsInteractionTrigger>();
            _trigger._isLocalPlayer = false;
            _trigger._mustBeFacing = false;
            var modes = _trigger._validGrabBagCategoriesForGameModes;
            for (var i = modes.Count - 1; i >= 0; i--)
                if (Array.IndexOf(Cats, (int)modes[i]._category) < 0) modes.RemoveAt(i);
            foreach (var c in Cats)
                if (!modes.ToArray().Any(m => (int)m._category == c)) modes.Add(new ReceiveItemsInteractionTrigger.ValidGrabBagCategoriesForGameMode { _category = (GrabBagCategory)c });
            _trigger._validGrabBagCategories.Clear();
            foreach (var c in Cats) _trigger._validGrabBagCategories.Add((GrabBagCategory)c);
        }
        var cam = LocalPlayer.MainCamTr;
        _trigger.transform.position = cam.position + (b.Top - cam.position).normalized * 1.2f;
        _open = b;
        _trigger.gameObject.SetActive(true);
        _trigger.BeginInteraction();
        Filter().RunCoro();
    }

    static IEnumerator Filter()
    {
        var hidden = new List<GameObject>();
        for (var t = 0f; t < 5 && !Giving; t += Time.deltaTime) yield return null;
        while (Giving)
        {
            var bag = _gic._grabBagController;
            if (_open == null || !_open.Root || _open.Done > 0 || _open.Ready > 0)
            {
                _gic.EndInteraction();
                break;
            }
            if (bag)
                foreach (var g in bag._categoryGroups)
                    foreach (var l in g._layoutItemGroups)
                        if (l && l.gameObject.activeSelf && !Value.ContainsKey(l._itemId))
                        {
                            l.gameObject.SetActive(false);
                            hidden.Add(l.gameObject);
                        }
            yield return null;
        }
        foreach (var g in hidden) if (g) g.SetActive(true);
        _open = null;
        if (_trigger) _trigger.gameObject.SetActive(false);
    }

    static bool Ours(GiveItemsController c) => _trigger && c && c.Target == _trigger.transform && _open != null;

    [HarmonyPatch(typeof(GiveItemsController), nameof(GiveItemsController.TryAddItem))]
    static class OnGive
    {
        static bool Prefix(GiveItemsController __instance, ItemInstance itemInstance, ref bool __result)
        {
            if (!Ours(__instance)) return true;
            var id = itemInstance?._itemID ?? 0;
            __result = Value.ContainsKey(id) && _open.Done <= 0 && _open.Ready <= 0;
            if (__result) Feed(_open, id);
            return false;
        }
    }

    [HarmonyPatch(typeof(GiveItemsController), nameof(GiveItemsController.IsValid))]
    static class OnValid
    {
        static void Postfix(GiveItemsController __instance, ref bool __result)
        {
            if (Ours(__instance)) __result = true;
        }
    }

    [HarmonyPatch(typeof(GrabBagController), nameof(GrabBagController.CanDoGiveInteraction))]
    static class OnCanGive
    {
        static void Postfix(ItemInstance itemInstance, ref bool __result)
        {
            if (Giving && _open != null) __result = itemInstance != null && Value.ContainsKey(itemInstance._itemID) && _open.Done <= 0 && _open.Ready <= 0;
        }
    }

    static void Feed(Bin b, int id)
    {
        var top = HeapTop(b);
        Puff(top);
        Sound(Dirt, top);
        if (BoltNetwork.isClient && Value.TryGetValue(id, out var v))
        {
            b.Fill = Mathf.Min(b.Cap - 0.01f, b.Fill + v.Pts);
            Show(b);
        }
        Net.Event.Ask(Net.Kind.Feed, b.Pos, id);
    }

    static void Take(Bin b)
    {
        if (!Pot.Holding(out var pot)) return;
        var got = Mathf.Min(Mathf.FloorToInt(b.Ready + 0.01f), PotCap - Pot.Amount);
        if (got <= 0) return;
        Pot.Add(pot, got);
        Puff(HeapTop(b));
        Sound(Dirt, HeapTop(b));
        if (BoltNetwork.isClient)
        {
            b.Ready = Mathf.Max(0, b.Ready - got);
            Show(b);
        }
        Net.Event.Ask(Net.Kind.Take, b.Pos, got);
    }

    public static int Handle(Net.Kind kind, Vector3 at, int n)
    {
        if (Near(at, 0.5f) is not { } b) return Mathf.Max(0, n);
        var back = 0;
        if (kind == Net.Kind.Feed)
        {
            if (b.Done > 0 || b.Ready > 0 || !Value.TryGetValue(n, out var v)) back = n;
            else
            {
                b.Fill = Mathf.Min(b.Cap, b.Fill + v.Pts);
                b.Heat += v.Pts * v.Slow;
                if (b.Fill >= b.Cap) b.Done = Soil.Now + Hours[b.Size] * 3600 * Mathf.Clamp(b.Heat / b.Fill, 0.6f, 2f);
            }
        }
        else
        {
            var got = Mathf.Clamp(n, 0, Mathf.FloorToInt(b.Ready + 0.01f));
            back = Mathf.Max(0, n) - got;
            b.Ready = Mathf.Max(0, b.Ready - got);
            if (b.Ready < 0.5f) b.Ready = 0;
        }
        Show(b);
        Net.Event.Share(new List<Bin> { b });
        return back;
    }

    public static void Back(Net.Kind kind, int n)
    {
        if (n <= 0 || !LocalPlayer.Inventory) return;
        if (kind == Net.Kind.Feed) LocalPlayer.Inventory.AddItem(n, 1, true, false, null);
        else Pot.Back(n);
    }

    public static List<Bin> Live() => All.Where(b => b.Root).ToList();

    public static void Apply(Vector3 pos, byte size, float fill, float heat, float done, float ready)
    {
        var s = new[] { pos.x, pos.y, pos.z, 0, size, fill, heat, done, ready };
        if (Near(pos, 0.3f) is { } b)
        {
            Set(b, s);
            Show(b);
            return;
        }
        Pending.RemoveAll(p => Soil.Flat(new Vector3(p[0], 0, p[2]) - pos) < 0.09f);
        Pending.Add(s);
    }

    public static List<float[]> Save() => All.Where(b => b.Root).Select(b => new[] { b.Pos.x, b.Pos.y, b.Pos.z, b.Yaw, b.Size, b.Fill, b.Heat, b.Done, b.Ready }).Concat(Pending).ToList();

    public static void Load(List<float[]> list)
    {
        Pending.Clear();
        foreach (var s in list ?? new List<float[]>())
        {
            if (s.Length < 9) continue;
            if (Near(new Vector3(s[0], s[1], s[2]), 0.3f) is { } b)
            {
                Set(b, s);
                Show(b);
                b.Claimed = true;
            }
            else Pending.Add(s);
        }
        if (Pending.Count > 0 && !_restoring) Restore().RunCoro();
    }

    static IEnumerator Restore()
    {
        _restoring = true;
        while (!World.Ready) yield return new WaitForSeconds(1);
        yield return new WaitForSeconds(4);
        _restoring = false;
        if (BoltNetwork.isClient) yield break;
        foreach (var s in Pending.ToList())
        {
            var at = new Vector3(s[0], s[1], s[2]);
            if (Near(at, 0.3f) != null) continue;
            // Not where it was written down: a raft carried it off (saves before 2.1.11 kept where it was built). The game
            // put the bin back on the raft, so it isn't lost: the bin of that size with no saved state takes this one.
            var moved = All.Where(b => b.Root && !b.Claimed && b.Size == (s[4] > 0.5f ? 1 : 0)).OrderBy(b => Soil.Flat(b.Pos - at)).FirstOrDefault();
            if (moved != null)
            {
                Set(moved, s);
                Show(moved);
                moved.Claimed = true;
                Pending.Remove(s);
                continue;
            }
            var recipe = Recipe(s[4] > 0.5f ? LargeId : MediumId);
            if (!recipe || !recipe._builtPrefab) continue;
            var go = BoltNetwork.isRunning ? BoltNetwork.Instantiate(recipe._builtPrefab, new Vector3(s[0], s[1], s[2]), Quaternion.Euler(0, s[3], 0)).gameObject : Object.Instantiate(recipe._builtPrefab, new Vector3(s[0], s[1], s[2]), Quaternion.Euler(0, s[3], 0));
            go.SetActive(true);
        }
    }
}

public static class Pot
{
    public const int Id = 517, Toss = 10;
    public static int Amount;
    static bool _busy;

    public class Data
    {
        public int Amount;
    }

    public class Saver : ICustomSaveable<Data>
    {
        public string Name => "GardenBedsPot";
        public bool IncludeInPlayerSave => true;
        public Data Save() => new() { Amount = Amount };
        public void Load(Data data) => Amount = Mathf.Clamp(data?.Amount ?? 0, 0, Bins.PotCap);
    }

    static CookingPotController Held()
    {
        var inv = LocalPlayer.Inventory;
        return inv && inv.RightHandItem?._itemID == Id && _pot && _pot.isActiveAndEnabled ? _pot : null;
    }

    public static bool Holding(out CookingPotController pot)
    {
        pot = Held();
        return pot && !_busy && (pot._module == null || pot._module.CurrentVolume <= 0.01f);
    }

    public static bool CanTake() => Holding(out _) && Amount < Bins.PotCap;

    public static void Clear()
    {
        Amount = 0;
        _busy = _down = false;
    }

    public static void Back(int n)
    {
        Amount = Mathf.Clamp(Amount - n, 0, Bins.PotCap);
        Show(Held());
    }

    public static void Add(CookingPotController pot, int n)
    {
        Amount = Mathf.Clamp(Amount + n, 0, Bins.PotCap);
        Show(pot);
        Tip(pot, 30, 0.18f, 0.05f, 0.25f).RunCoro();
    }

    static CookingPotController _pot;
    static Transform _palmL, _palmR;
    static readonly int EmptyItem = Animator.StringToHash("EmptyItem");
    const string Contents = "GardenBedsCompost";
    const float Rim = 0.22f, Cup = 250, Drop = 15;
    const string PourSound = "event:/SotF Events/player sounds/Cooking/cooking_Pot_WaterEmpty", Whoosh = "event:/player/foley/whoosh/stick_whoosh";

    static void Show(CookingPotController pot)
    {
        var (mesh, mat, _) = Bins.ClumpMesh;
        if (!pot || !mesh) return;
        var heap = pot.transform.Find(Contents);
        if (!heap)
        {
            var go = new GameObject(Contents) { layer = pot._liquidSurfaceModel ? pot._liquidSurfaceModel.gameObject.layer : pot.gameObject.layer };
            heap = go.transform;
            heap.SetParent(pot.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        }
        heap.gameObject.SetActive(Amount > 0);
        if (Amount <= 0) return;
        var k = Amount / (float)Bins.PotCap;
        var b = mesh.bounds;
        var w = Mathf.Lerp(0.16f, 0.36f, Mathf.Clamp01(k * 2));
        var s = new Vector3(w / b.size.x, Mathf.Lerp(0.03f, 0.09f, k) / b.size.y, w / b.size.z);
        heap.localScale = s;
        heap.localPosition = new Vector3(-b.center.x * s.x, Mathf.Lerp(pot._emptyVolumeHeight + 0.04f, Rim + 0.04f, k) - b.max.y * s.y, -b.center.z * s.z);
    }

    [HarmonyPatch(typeof(CookingPotController), nameof(CookingPotController.UpdateStewVisuals))]
    static class OnEquip
    {
        static void Postfix(CookingPotController __instance)
        {
            if (!Mine(__instance)) return;
            _pot = __instance;
            Show(__instance);
        }
    }

    [HarmonyPatch(typeof(CookingPotController), nameof(CookingPotController.OnTryDrink))]
    static class OnClick
    {
        static bool Prefix(CookingPotController __instance) => Amount <= 0 || !Mine(__instance);
    }

    [HarmonyPatch(typeof(CookingPotController), nameof(CookingPotController.OnDumpOut))]
    static class OnDump
    {
        static bool Prefix(CookingPotController __instance)
        {
            if (!Mine(__instance) || Amount <= 0 && !Water(__instance)) return true;
            if (!_busy && !LocalPlayer.IsInMidAction) Hold(__instance, InputSystem.InputMapping.@default.SecondaryAction).RunCoro();
            return false;
        }
    }

    [HarmonyPatch(typeof(PlayerRefillContainerAction), nameof(PlayerRefillContainerAction.RefillContainer))]
    static class NoWater
    {
        static bool Prefix() => Amount <= 0 || Held() == null;
    }

    static bool Mine(Component c) => LocalPlayer.Transform && c.transform.IsChildOf(LocalPlayer.Transform);

    static bool _down;

    public static void Tick()
    {
        if (Amount <= 0)
        {
            _down = false;
            return;
        }
        var pot = Held();
        var press = pot && LocalPlayer.IsInWorld && InputSystem.InputMapping.@default.PrimaryAction.IsPressed();
        if (press && !_down && !_busy && !LocalPlayer.IsInMidAction) Hold(pot, InputSystem.InputMapping.@default.PrimaryAction).RunCoro();
        _down = press;
    }

    static IEnumerator Hold(CookingPotController pot, UnityEngine.InputSystem.InputAction action)
    {
        _busy = true;
        var t0 = Time.time;
        while (Time.time - t0 < 0.28f && action.IsPressed()) yield return null;
        var all = action.IsPressed();
        _busy = false;
        yield return Fling(pot, all);
    }

    static bool Grips(Transform pot, out Vector3 pivot, out Vector3 axis)
    {
        (pivot, axis) = (default, default);
        if (!_palmL || !_palmR)
        {
            var hand = pot;
            while (hand && hand.name != "RightHand") hand = hand.parent;
            var spine = hand;
            while (spine && spine.name != "Spine2") spine = spine.parent;
            _palmR = hand ? hand.Find("RightHandMiddlePalm1") : null;
            if (spine)
                foreach (var c in spine.GetComponentsInChildren<Transform>(true))
                    if (c.name == "LeftHandMiddlePalm1") _palmL = c;
        }
        if (!_palmL || !_palmR) return false;
        var l = pot.parent.InverseTransformPoint(_palmL.position);
        var r = pot.parent.InverseTransformPoint(_palmR.position);
        (pivot, axis) = ((l + r) / 2, (r - l).normalized);
        return true;
    }

    static IEnumerator Tip(CookingPotController pot, float peak, float tilt, float hold, float back)
    {
        var t = pot.transform;
        if (!Grips(t, out var pivot, out var axis)) yield break;
        var (pos, rot) = (t.localPosition, t.localRotation);
        var fwd = LocalPlayer.MainCamTr.forward;
        if (Vector3.Dot(t.parent.rotation * (Quaternion.AngleAxis(10, axis) * rot) * Vector3.up, fwd) < Vector3.Dot(t.up, fwd)) peak = -peak;
        for (var e = 0f; e < tilt + hold + back && t; e += Time.deltaTime)
        {
            var a = e < tilt ? e / tilt : e < tilt + hold ? 1 : Mathf.Clamp01(1 - (e - tilt - hold) / back);
            var q = Quaternion.AngleAxis(a * a * (3 - 2 * a) * peak, axis);
            t.localRotation = q * rot;
            t.localPosition = pivot + q * (pos - pivot);
            yield return null;
        }
        if (!t) yield break;
        t.localRotation = rot;
        t.localPosition = pos;
    }

    static (float Wait, float Pour, int Bursts) Timing(bool all, bool water) => all ? (0.95f, 0.95f, water ? 16 : 10) : water ? (0.15f, 0.3f, 5) : (0.12f, 0.06f, 1);

    static bool Water(CookingPotController pot) => pot && pot._module is { CurrentVolume: > 1 } m && (!m.Recipe || m.Recipe.name.Contains("Water"));

    static IEnumerator Fling(CookingPotController pot, bool all)
    {
        if (_busy || !pot || Held() is not { } held || held.Pointer != pot.Pointer || Amount <= 0 && !Water(pot)) yield break;
        _busy = true;
        var water = Amount <= 0;
        var m = pot._module;
        var ml = !water ? 0 : all ? m.CurrentVolume : Mathf.Min(Cup, m.CurrentVolume);
        var n = water ? Mathf.Max(1, Mathf.RoundToInt(ml / Drop)) : all ? Amount : Mathf.Min(Toss, Amount);
        var t = pot.transform;
        var anim = pot._playerAnimator;
        var (wait, pour, _) = Timing(all, water);
        Vector3 Mouth() => t ? t.position + t.up * Rim : LocalPlayer.MainCamTr.position + LocalPlayer.MainCamTr.forward * 0.5f;
        if (all)
        {
            anim.SetBool(EmptyItem, true);
            LocalPlayer.FpCharacter.SetIsInMidAction(true);
            if (!water) Hush().RunCoro();
        }
        else Tip(pot, water ? 70 : 55, wait, pour, water ? 0.3f : 0.25f).RunCoro();
        yield return new WaitForSeconds(wait);
        var aim = Aim(all);
        var seed = Random.Range(int.MinValue, int.MaxValue);
        Net.Event.Throw(Mouth(), aim, all ? -n : n, water, seed);
        Spray(Mouth, aim, n, all, water, seed, water ? ml / n : 1, c =>
        {
            if (water)
            {
                m.Empty(c * ml / n);
                if (m.CurrentVolume < 1) m.Empty();
                return;
            }
            Amount = Mathf.Max(0, Amount - c);
            Show(pot);
        }).RunCoro();
        for (var end = Time.time + (all ? 1.6f : pour + 0.3f); Time.time < end && (!all || anim && anim.GetBool(EmptyItem));) yield return null;
        if (all && anim && anim.GetBool(EmptyItem))
        {
            anim.SetBool(EmptyItem, false);
            LocalPlayer.FpCharacter.SetIsInMidAction(false);
        }
        _busy = false;
    }

    public static void Remote(Vector3 from, Vector3 aim, int n, bool all, bool water, int seed)
    {
        if (!World.Ds && n > 0 && n <= (water ? 150 : Bins.PotCap) && Soil.Flat(aim - from) < 64 && LocalPlayer.Transform && Soil.Flat(LocalPlayer.Transform.position - from) < 150 * 150)
            Spray(() => from, aim, n, all, water, seed, 0, null).RunCoro();
    }

    static Vector3 Aim(bool all)
    {
        var cam = LocalPlayer.MainCamTr;
        var feet = LocalPlayer.Transform.position;
        var flat = Vector3.ProjectOnPlane(cam.forward, Vector3.up);
        flat = flat.sqrMagnitude > 0.01f ? flat.normalized : LocalPlayer.Transform.forward;
        var (lo, hi) = all ? (1.8f, 4.5f) : (1.2f, 5f);
        var d = Mathf.Lerp(hi, lo, Mathf.Clamp01(-cam.forward.y / 0.85f));
        if (Cast(cam.position, cam.forward, 9, cam.position, out var hit))
        {
            var h = Mathf.Sqrt(Soil.Flat(hit.point - feet));
            if (h >= lo && h <= hi) return hit.point;
            d = Mathf.Clamp(h, lo, hi);
        }
        var p = feet + flat * d;
        return Cast(p + Vector3.up * 2.5f, Vector3.down, 6, p, out hit) ? hit.point : new Vector3(p.x, Beds.Ground(p), p.z);
    }

    static bool Cast(Vector3 from, Vector3 dir, float dist, Vector3 origin, out RaycastHit hit)
    {
        for (var i = 0; i < 4 && dist > 0; i++)
        {
            if (!Physics.Raycast(from, dir, out hit, dist, ~0, QueryTriggerInteraction.Ignore)) return false;
            if (!Mine(hit.collider) && (hit.point - origin).sqrMagnitude > 0.09f) return true;
            from = hit.point + dir * 0.01f;
            dist -= hit.distance + 0.01f;
        }
        hit = default;
        return false;
    }

    static Vector3 Launch(Vector3 from, Vector3 to, float angle)
    {
        var d = to - from;
        var flat = new Vector3(d.x, 0, d.z);
        var x = flat.magnitude;
        if (x < 0.05f) return Vector3.down * 0.5f;
        var tan = Mathf.Max(Mathf.Tan(angle * Mathf.Deg2Rad), (d.y + 0.3f) / x);
        var vx = x * Mathf.Sqrt(-Physics.gravity.y / (2 * (x * tan - d.y)));
        return flat / x * vx + Vector3.up * (vx * tan);
    }

    static (Vector3 At, float T, bool Ok) Land(Vector3 p, Vector3 v)
    {
        var prev = p;
        for (var t = 0.1f; t <= 3; t += 0.1f)
        {
            var next = p + v * t + Physics.gravity * (t * t / 2);
            var step = next - prev;
            var len = step.magnitude;
            if (Cast(prev, step / len, len, p, out var hit)) return (hit.point, t - 0.1f * (1 - Vector3.Distance(prev, hit.point) / len), true);
            prev = next;
        }
        return (prev, 3, false);

    }

    class Shot
    {
        public Transform Clump;
        public Vector3 P, V, Hit;
        public float T0, T;
        public bool Ok;
    }

    static IEnumerator Spray(Func<Vector3> from, Vector3 aim, int n, bool all, bool water, int seed, float each, Action<int> burst)
    {
        var (_, pour, bursts) = Timing(all, water);
        var rng = new System.Random(seed);
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        var start = from();
        var fwd = Vector3.ProjectOnPlane(aim - start, Vector3.up).normalized;
        var right = Vector3.Cross(Vector3.up, fwd);
        var k = Mathf.Clamp01(n / (water ? 2000f / Drop : Bins.PotCap));
        var (rx, rz) = all ? (Mathf.Lerp(0.5f, 1.5f, k), Mathf.Lerp(0.4f, 1.1f, k)) : water ? (0.18f, 0.28f) : (0.22f, 0.3f);

        var (lo, hi) = water ? all ? (6f, 22f) : (0f, 12f) : all ? (10f, 26f) : (5f, 18f);
        if (!water) Bins.Sound(Whoosh, start);
        else if (!all) Cut(Bins.Sound(PourSound, start), pour + 0.45f).RunCoro();
        else if (each <= 0) Bins.Sound(PourSound, start);
        var drops = water ? Drops() : null;
        var landed = each > 0 ? new Dictionary<Patch, float>() : null;
        var flight = new List<Shot>();
        var dead = new List<(Transform T, float At)>();
        var (left, sent, hits, t0) = (n, 0, 0, Time.time);
        while (left > 0 || flight.Count > 0 || dead.Count > 0)
        {
            var now = Time.time;
            var e = now - t0;
            var due = Mathf.Min(bursts, 1 + (int)(e / Mathf.Max(0.01f, pour / bursts)));
            while (sent < due && left > 0)
            {
                var c = sent == bursts - 1 ? left : Mathf.Min(left, Mathf.CeilToInt(n / (float)bursts));
                left -= c;
                sent++;
                var at = from();
                for (var i = 0; i < c; i++)
                {
                    var (a, r) = (R(0, Mathf.PI * 2), Mathf.Sqrt(R(0, 1)));
                    var to = aim + right * (Mathf.Cos(a) * r * rx) + fwd * (Mathf.Sin(a) * r * rz);
                    var s = new Shot { P = at + Random.insideUnitSphere * (water ? 0.03f : 0.06f), T0 = now };
                    s.V = Launch(s.P, to, R(lo, hi));
                    (s.Hit, s.T, s.Ok) = Land(s.P, s.V);
                    if (water) Drip(drops, s);
                    else s.Clump = Clump(s.P);
                    flight.Add(s);
                }
                burst?.Invoke(c);
            }
            for (var i = flight.Count - 1; i >= 0; i--)
            {
                var s = flight[i];
                var f = now - s.T0;
                if (f < s.T)
                {
                    if (s.Clump) s.Clump.position = s.P + s.V * f + Physics.gravity * (f * f / 2);
                    continue;
                }
                flight.RemoveAt(i);
                if (s.Clump)
                {
                    if (s.Ok)
                    {
                        s.Clump.position = s.Hit;
                        dead.Add((s.Clump, now + Random.Range(3f, 5f)));
                    }
                    else Object.Destroy(s.Clump.gameObject);
                }
                if (!s.Ok) continue;
                if (landed != null && Soil.Near(s.Hit, 0.75f) is { } p) landed[p] = landed.GetValueOrDefault(p) + each;
                if (water)
                {
                    if (hits++ % 4 == 0) Splash(s.Hit);
                    continue;
                }
                if (hits == 0) Bins.Sound(Bins.Dirt, s.Hit);
                if (hits++ % 6 == 0) Bins.Puff(s.Hit, false);
            }
            var dt = Time.deltaTime;
            for (var i = dead.Count - 1; i >= 0; i--)
            {
                var (c, at) = dead[i];
                if (!c)
                {
                    dead.RemoveAt(i);
                    continue;
                }
                if (now < at) continue;
                c.localScale *= 1 - Mathf.Min(0.9f, dt * 3);
                if (c.localScale.x >= 0.005f) continue;
                Object.Destroy(c.gameObject);
                dead.RemoveAt(i);
            }
            if (landed != null && left == 0 && flight.Count == 0)
            {
                Send(landed, water);
                landed = null;
            }
            if (e > 12) break;
            yield return null;
        }
        foreach (var s in flight) if (s.Clump) Object.Destroy(s.Clump.gameObject);
        foreach (var (c, _) in dead) if (c) Object.Destroy(c.gameObject);
        if (landed != null) Send(landed, water);
    }

    static void Send(Dictionary<Patch, float> landed, bool water)
    {
        if (!water)
            foreach (var (p, count) in landed) Net.Event.Ask(Net.Kind.Compost, p.Pos, Mathf.RoundToInt(count));
        else if (landed.Count > 0 && landed.Values.Sum() is var total and >= Soil.Sip / 2)
            Net.Event.Ask(Net.Kind.Water, landed.OrderByDescending(x => x.Value).First().Key.Pos, Mathf.Max(1, Mathf.RoundToInt(total / Soil.Sip)));
        landed.Clear();
    }

    static Transform Clump(Vector3 at)
    {
        var mesh = Bins.ClumpMesh;
        var go = new GameObject("GardenBedsClump");
        go.AddComponent<MeshFilter>().sharedMesh = mesh.Mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = mesh.Mat;
        var t = go.transform;
        var size = Random.Range(0.07f, 0.12f);
        var b = mesh.Mesh.bounds.size;
        t.localScale = new Vector3(size / b.x, size * 0.6f / b.y, size / b.z);
        t.SetPositionAndRotation(at, Random.rotation);
        return t;
    }

    static ParticleSystem _drops;
    static Material _drip;
    static bool _dripTried; // scan is slow, so only once per session

    static ParticleSystem Drops()
    {
        if (_drops) return _drops;
        if (!_drip && !_dripTried)
        {
            _dripTried = true;
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                if (m.name == "WaterFXRefractiveDrip")
                {
                    _drip = m;
                    break;
                }
        }
        if (!_drip) return null;
        var go = new GameObject("GardenBedsDrops");
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifierMultiplier = 1;
        main.maxParticles = 4000;
        var emission = ps.emission;
        emission.enabled = false;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = _drip;
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.03f;
        r.lengthScale = 0;
        ps.Play();
        return _drops = ps;
    }

    static void Drip(ParticleSystem ps, Shot s)
    {
        if (!ps) return;
        for (var dt = 0f; dt < Mathf.Min(0.12f, s.T); dt += 0.02f)
            ps.Emit(s.P + s.V * dt + Physics.gravity * (dt * dt / 2), s.V + Physics.gravity * dt, Random.Range(0.018f, 0.03f), s.T - dt, new Color32(255, 255, 255, 255));
    }

    static void Splash(Vector3 at) => ImpactEffectManager.SpawnSurfaceImpactObject(ImpactEffectManager.ParticleType.WaterImpact, at, Quaternion.LookRotation(Vector3.up), Vector3.zero, false);

    static IEnumerator Cut(FMOD.Studio.EventInstance sound, float after)
    {
        yield return new WaitForSeconds(after);
        sound.stop(FMOD.Studio.STOP_MODE.ALLOWFADEOUT);
    }

    static IEnumerator Hush()
    {
        if (!FMOD_StudioSystem.TryGetInstance(out var fmod, false)) yield break;
        var desc = fmod.GetEventDescription(PourSound, false);
        var seen = new HashSet<IntPtr>();
        var first = true;
        for (var end = Time.time + 0.5f; Time.time < end;)
        {
            if (desc.getInstanceList(out var list) == FMOD.RESULT.OK && list != null)
            {
                foreach (var i in list)
                    if (seen.Add(i.handle) && !first) i.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
                first = false;
            }
            yield return null;
        }
    }
}
