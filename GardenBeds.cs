using System.Collections;
using Bolt;
using Construction;
using HarmonyLib;
using RedLoader;
using RedLoader.Utils;
using Sons.Crafting.Structures;
using Sons.Gameplay;
using Sons.Gameplay.Gardening;
using SonsSdk;
using SonsSdk.Attributes;
using SonsSdk.Networking;
using TheForest.Utils;
using UdpKit;
using UnityEngine;

namespace GardenBeds;

public class GardenBeds : SonsMod, ICustomSaveable<Soil.Data>, IOnBeforeLoadSaveReceiver
{
    static readonly HashSet<string> Errors = new();

    public GardenBeds() => HarmonyPatchAll = true;

    public string Name => "GardenBeds";
    public bool IncludeInPlayerSave => false;
    public Soil.Data Save() => Soil.Save();
    public void Load(Soil.Data data) => Soil.Load(data);

    bool _setup;

    public void OnBeforeLoadSave()
    {
        Setup();
        Hoe.Register();
    }

    protected override void OnSdkInitialized() => Setup();

    // A dedicated server never calls OnSdkInitialized: it sets up here (before the save is read) or at the game start.
    void Setup()
    {
        if (_setup) return;
        _setup = true;
        Hoe.Register();
        Packets.Register(Net.Event);
        SonsSaveTools.Register(this);
        SonsSaveTools.Register(new Pot.Saver());
        SonsSaveTools.Register(new Hoe.Saver());
        RedLoader.GlobalEvents.OnUpdate.Subscribe(Tick);
        SdkEvents.OnSonsSceneInitialized.Subscribe(s =>
        {
            if (s != ESonsScene.Title) return;
            World.Reset();
            Beds.Waiting.Clear();
            Soil.Clear();
            Bins.Clear();
            Pot.Clear();
            Hoe.Clear();
        });
    }

    static void Tick()
    {
        try
        {
            if (Beds.Waiting.Count > 0 && World.Ready) Beds.Later();
            Soil.Tick();
            Bins.Tick();
            Pot.Tick();
        }
        catch (Exception e)
        {
            if (Errors.Add(e.Message)) RLog.Error("[GardenBeds] " + e);
        }
    }

    protected override void OnGameStart()
    {
        Setup();
        World.Started = true;
        Hoe.Init();
        Hoe.Restore();
        Bins.Register();
        if (BoltNetwork.isClient) Net.Event.Ask(Net.Kind.Hello, default, 0);
    }
}

// Is there a world to garden in? A dedicated server has no player, no camera and no screen: it waits for the game to
// start and for the ground to load (asked twice a second, only until it is there), then keeps the beds and bins and
// answers the players.
public static class World
{
    public static bool Ds => LoaderEnvironment.IsDedicatedServer;
    public static bool Started;
    static bool _ground;
    static float _askAt;

    public static bool Ready => Ds ? Started && Ground() : LocalPlayer.IsInWorld;

    static bool Ground()
    {
        if (_ground) return true;
        if (Time.time < _askAt) return false;
        _askAt = Time.time + 0.5f;
        return _ground = Terrain.activeTerrain && Physics.Raycast(new Vector3(0, 1000, 0), Vector3.down, 2000, ~0, QueryTriggerInteraction.Ignore);
    }

    public static void Reset() => Started = _ground = false;
}

public static class Beds
{
    public const float Pitch = 1.13f;
    const float Sink = 0.85f, Snap = 4f, Fit = Pitch * 1.03f, MaxSlope = 0.9f, Mown = 2.2f;
    const int PlanterRecipe = 40;
    static readonly string[] StickParts = { "LOD0", "PlanterFloorLOD1", "PlanterFloorLOD2" };
    static readonly HashSet<string> Soft = new() { "Grass", "Dirt", "Leaves", "Mud" };

    static readonly List<(Vector3 Pos, float Yaw, float Until)> Recent = new();
    static readonly HashSet<int> Rising = new();

    public static bool IsBed(Transform root) => root && Ground(root.position) - root.position.y is > 0.5f and < 1.6f && root.Find("Dirt");

    public static float Ground(Vector3 p)
    {
        var t = Terrain.activeTerrain;
        return t ? t.SampleHeight(p) + t.transform.position.y : p.y;
    }

    static bool Taken(Vector3 p)
    {
        Recent.RemoveAll(r => Time.time > r.Until);
        return Soil.Near(p, 0.45f) != null || Recent.Exists(r => Soil.Flat(r.Pos - p) < 0.2f);
    }

    public static Vector3 Cell(Vector3 p, Vector3 facing, out float yaw)
    {
        var anchor = Soil.Near(p, Snap);
        Vector3 origin;
        if (anchor != null)
        {
            origin = anchor.Pos;
            yaw = anchor.Yaw;
        }
        else if (Recent.Count > 0 && Recent.OrderBy(x => Soil.Flat(x.Pos - p)).First() is var r && Soil.Flat(r.Pos - p) < Snap * Snap)
        {
            origin = r.Pos;
            yaw = r.Yaw;
        }
        else
        {
            origin = p;
            yaw = Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg;
        }
        var rot = Quaternion.Euler(0, yaw, 0);
        var u = rot * Vector3.forward;
        var v = rot * Vector3.right;
        var d = p - origin;
        var cell = origin + u * (Mathf.Round(Vector3.Dot(d, u) / Pitch) * Pitch) + v * (Mathf.Round(Vector3.Dot(d, v) / Pitch) * Pitch);
        cell.y = Ground(cell);
        return cell;
    }

    public static List<Vector3> Row(Vector3 p, Vector3 facing, int width, out float yaw)
    {
        var center = Cell(p, facing, out yaw);
        var cells = new List<Vector3> { center };
        if (width < 2) return cells;
        var rot = Quaternion.Euler(0, yaw, 0);
        var across = Mathf.Abs(Vector3.Dot(rot * Vector3.forward, facing)) < Mathf.Abs(Vector3.Dot(rot * Vector3.right, facing)) ? rot * Vector3.forward : rot * Vector3.right;
        for (var i = 1; i <= width / 2; i++)
            foreach (var s in new[] { 1, -1 })
            {
                var c = center + across * (Pitch * i * s);
                c.y = Ground(c);
                cells.Add(c);
            }
        return cells;
    }

    public static bool Free(Vector3 c, float yaw)
    {
        if (Taken(c) || FootstepManager.Instance is not { } fm || !Soft.Contains(fm.GetUnderfootSurface(c, false, 0).ToString())) return false;
        if (Sons.Physics.WaterUtilities.WorldPositionDepthInWater(c + Vector3.up * 0.05f, false) > 0) return false;
        var t = Terrain.activeTerrain;
        var local = c - t.transform.position;
        if (t.terrainData.GetInterpolatedNormal(local.x / t.terrainData.size.x, local.z / t.terrainData.size.z).y < MaxSlope) return false;
        if (!Physics.Raycast(c + Vector3.up * 2.5f, Vector3.down, out var hit, 4, ~0, QueryTriggerInteraction.Ignore) || !hit.collider.TryCast<TerrainCollider>()) return false;
        foreach (var col in Physics.OverlapBox(c + Vector3.up * 0.7f, new Vector3(0.45f, 0.55f, 0.45f), Quaternion.Euler(0, yaw, 0), ~0, QueryTriggerInteraction.Ignore))
            if (!col.TryCast<TerrainCollider>() && !col.attachedRigidbody && !InBed(col.transform) && !(LocalPlayer.Transform && col.transform.IsChildOf(LocalPlayer.Transform))) return false;
        return true;
    }

    static bool InBed(Transform t)
    {
        for (var i = 0; i < 3 && t; i++, t = t.parent)
            if (t.Find("GardenPlot")) return true;
        return false;
    }

    public static void Till(Vector3 p, float yaw)
    {
        if (Taken(p) || !StructureCraftingSystem.TryGetInstance(out var sys)) return;
        StructureRecipe recipe = null;
        foreach (var r in sys._recipeDatabase._recipes)
            if (r._id == PlanterRecipe) recipe = r;
        if (recipe == null) return;
        Recent.Add((p, yaw, Time.time + 10));
        p.y = Ground(p) - Sink;
        // (A dedicated server has no input to keep.)
        if (World.Ds)
        {
            sys.PlaceStructureNode(recipe, p, Quaternion.Euler(0, yaw, 0), true, default, true, false, null);
            return;
        }
        var building = Sons.Input.InputSystem.GetState(InputState.StructureCrafting);
        sys.PlaceStructureNode(recipe, p, Quaternion.Euler(0, yaw, 0), true, default, true, false, null);
        Sons.Input.InputSystem.SetState(InputState.StructureCrafting, building);
    }

    public static void Work(List<Vector3> cells, float yaw)
    {
        foreach (var c in cells.Where(c => Free(c, yaw)))
        {
            if (BoltNetwork.isClient) Recent.Add((c, yaw, Time.time + 10));
            Net.Event.Ask(Net.Kind.Till, c, Mathf.RoundToInt(Mathf.Repeat(yaw, 360) * 100));
        }
    }

    // A dedicated server builds the saved beds before its ground is loaded, when a bed cannot be told from a planter yet:
    // they are looked at again once it is there.
    public static readonly List<GardenPlot> Waiting = new();

    public static void Later()
    {
        foreach (var plot in Waiting.ToList()) if (plot) Prepare(plot);
        Waiting.Clear();
    }

    static void Prepare(GardenPlot plot)
    {
        if (World.Ds && !World.Ready)
        {
            if (!Waiting.Contains(plot)) Waiting.Add(plot);
            return;
        }
        var t = plot.transform;
        var root = t.parent;
        if (!IsBed(root)) return;
        foreach (var name in StickParts) root.Find(name)?.gameObject.SetActive(false);
        if (root.Find("Dirt") is { } dirt && !Rising.Contains(dirt.GetInstanceID()))
        {
            Spread(root, dirt);
            if (Recent.Exists(r => r.Until - Time.time > 8 && Soil.Flat(r.Pos - root.position) < 0.16f)) Rise(dirt).RunCoro();
        }
        if (root.Find("GrassRemover") is { } grass && grass.GetComponent<MeshRenderer>() is { } mower)
        {
            var p = grass.position;
            grass.position = new Vector3(p.x, Ground(p), p.z);
            grass.localScale = new Vector3(Mown, grass.localScale.y, Mown);
            mower.enabled = true;
        }
        if (plot.GetComponent<SphereCollider>() is { } sphere)
        {
            sphere.radius = 0.5f / t.lossyScale.x;
            sphere.center = t.InverseTransformVector(Vector3.up * 0.45f);
        }
        Soil.Track(plot);
    }

    static void Spread(Transform root, Transform dirt)
    {
        var b = dirt.GetComponent<MeshFilter>()?.sharedMesh?.bounds;
        if (b is not { } bounds || bounds.size.x <= 0 || bounds.size.z <= 0) return;
        var s = new Vector3(Fit / bounds.size.x, dirt.localScale.y, Fit / bounds.size.z);
        dirt.localScale = s;
        dirt.localPosition = new Vector3(-bounds.center.x * s.x, dirt.localPosition.y, -bounds.center.z * s.z);
    }

    [HarmonyPatch(typeof(GardenPlot), nameof(GardenPlot.Awake))]
    static class OnPlot
    {
        static void Postfix(GardenPlot __instance) => Prepare(__instance);
    }

    [HarmonyPatch(typeof(GardenPlot), nameof(GardenPlot.Attached))]
    static class OnAttached
    {
        static void Postfix(GardenPlot __instance) => Prepare(__instance);
    }

    [HarmonyPatch(typeof(PlayerRelocateScrewStructureAction), nameof(PlayerRelocateScrewStructureAction.CanBeDismantled))]
    static class KeepBed
    {
        static void Postfix(IScrewStructure structure, ref bool __result)
        {
            if (__result && structure?.TryCast<Component>() is { } c && IsBed(c.transform)) __result = false;
        }
    }

    [HarmonyPatch(typeof(ScrewStructureLinker), nameof(ScrewStructureLinker.SetSupportingStructures))]
    static class Apart
    {
        static void Prefix(ScrewStructureLinker __instance, Il2CppSystem.Collections.Generic.List<ScrewStructureLinker> supportingStructure)
        {
            if (supportingStructure == null || !IsBed(__instance.transform)) return;
            for (var i = supportingStructure.Count - 1; i >= 0; i--)
                if (supportingStructure[i] && IsBed(supportingStructure[i].transform)) supportingStructure.RemoveAt(i);
        }
    }

    static IEnumerator Rise(Transform dirt, bool sink = false)
    {
        var id = dirt.GetInstanceID();
        Rising.Add(id);
        var end = dirt.position;
        var scale = dirt.localScale;
        for (var t = 0f; t < 1 && dirt; t += Time.deltaTime / 0.6f)
        {
            var k = sink ? 1 - t * t : 1 - (1 - t) * (1 - t) * (1 - t);
            dirt.position = end + Vector3.down * (0.2f * (1 - k));
            dirt.localScale = new Vector3(scale.x, scale.y * Mathf.Lerp(0.4f, 1, k), scale.z);
            yield return null;
        }
        for (var w = 0f; sink && w < 2 && dirt; w += Time.deltaTime) yield return null;
        Rising.Remove(id);
        if (!dirt) yield break;
        dirt.position = end;
        dirt.localScale = scale;
    }

    static Patch _filling;

    [HarmonyPatch(typeof(ShovelAnimController), nameof(ShovelAnimController.TryDig))]
    static class OnDig
    {
        static bool Prefix(ShovelAnimController __instance, Vector3 aimBase, Vector3 aimDir)
        {
            if (!LocalPlayer.Transform || !__instance.transform.IsChildOf(LocalPlayer.Transform)) return true;
            var p = aimBase + aimDir * Mathf.Clamp((aimBase.y - Ground(aimBase)) / Mathf.Max(0.2f, -aimDir.y), 0, 3);
            _filling = Soil.Near(p, 0.7f);
            return _filling == null || _filling.Plot.IsEmpty();
        }
    }

    [HarmonyPatch(typeof(ShovelAnimController), nameof(ShovelAnimController.CreateTerrainDigHole))]
    static class OnHole
    {
        static bool Prefix(ShovelAnimController __instance)
        {
            if (_filling == null || !LocalPlayer.Transform || !__instance.transform.IsChildOf(LocalPlayer.Transform)) return true;
            var p = _filling;
            _filling = null;
            if (!p.Plot || !p.Plot.IsEmpty()) return false;
            if (p.Dirt) Rise(p.Dirt.transform, true).RunCoro();
            Bins.Puff(p.Pos);
            Bins.Sound(Bins.Dirt, p.Pos);
            Net.Event.Ask(Net.Kind.Fill, p.Pos, 0);
            return false;
        }
    }

    public static void Fill(Patch p) => Bury(p.Plot.transform.parent.gameObject).RunCoro();

    static IEnumerator Bury(GameObject root)
    {
        if (root.transform.Find("Dirt") is { } dirt && !Rising.Contains(dirt.GetInstanceID())) Rise(dirt, true).RunCoro();
        yield return new WaitForSeconds(0.7f);
        if (!root) yield break;
        if (root.GetComponent<BoltEntity>() is { } e && e.isAttached) BoltNetwork.Destroy(root);
        else UnityEngine.Object.Destroy(root);
    }
}

public class Net : Packets.NetEvent
{
    public enum Kind : byte { Till, Water, Compost, Hello, State, Feed, Take, Bins, Fill, Toss, Back, Throw }

    public static readonly Net Event = new();
    public override string Id => "GardenBeds_Net";

    public void Ask(Kind kind, Vector3 at, int n)
    {
        if (!BoltNetwork.isClient)
        {
            Handle(kind, at, n);
            return;
        }
        var p = NewPacket(17, GlobalTargets.OnlyServer);
        p.Packet.WriteByte((byte)kind);
        p.Packet.WriteFloat(at.x);
        p.Packet.WriteFloat(at.y);
        p.Packet.WriteFloat(at.z);
        p.Packet.WriteInt(n);
        Send(p);
    }

    static ulong Me => LocalPlayer.Transform && LocalPlayer.Transform.GetComponent<BoltEntity>() is { } e && e.isAttached ? e.networkId.PackedValue : 0;

    public void Throw(Vector3 from, Vector3 aim, int n, bool water, int seed) => Throw(Me, from, aim, n, water, seed, BoltNetwork.isClient ? GlobalTargets.OnlyServer : GlobalTargets.Others);

    void Throw(ulong who, Vector3 from, Vector3 aim, int n, bool water, int seed, GlobalTargets to)
    {
        if (!BoltNetwork.isRunning) return;
        var p = NewPacket(42, to);
        p.Packet.WriteByte((byte)Kind.Throw);
        p.Packet.WriteULong(who);
        foreach (var v in new[] { from.x, from.y, from.z, aim.x, aim.y, aim.z }) p.Packet.WriteFloat(v);
        p.Packet.WriteInt(n);
        p.Packet.WriteByte(water ? (byte)1 : (byte)0);
        p.Packet.WriteInt(seed);
        Send(p);
    }

    static void Handle(Kind kind, Vector3 at, int n, BoltConnection from = null)
    {
        if (kind is Kind.Feed or Kind.Take)
        {
            if (Bins.Handle(kind, at, n) is var back and > 0)
            {
                if (from != null) Back(from, kind, back);
                else Bins.Back(kind, back);
            }
        }
        else Soil.Handle(kind, at, n);
        if (kind == Kind.Hello) Bins.Share(null);
    }

    static void Back(BoltConnection to, Kind kind, int n)
    {
        var p = Event.NewPacket(6, to);
        p.Packet.WriteByte((byte)Kind.Back);
        p.Packet.WriteByte((byte)kind);
        p.Packet.WriteInt(n);
        Event.Send(p);
    }

    public void Share(List<Patch> list)
    {
        if (list.Count == 0 || !BoltNetwork.isServer) return;
        for (var i = 0; i < list.Count; i += 40)
        {
            var n = Mathf.Min(40, list.Count - i);
            var p = NewPacket(5 + n * 16, GlobalTargets.Others);
            p.Packet.WriteByte((byte)Kind.State);
            p.Packet.WriteInt(n);
            foreach (var s in list.Skip(i).Take(n))
            {
                p.Packet.WriteFloat(s.Pos.x);
                p.Packet.WriteFloat(s.Pos.z);
                p.Packet.WriteFloat(s.Wet);
                p.Packet.WriteFloat(s.Rich);
            }
            Send(p);
        }
    }

    public void Share(List<Bin> list)
    {
        if (list.Count == 0 || !BoltNetwork.isServer) return;
        for (var i = 0; i < list.Count; i += 20)
        {
            var n = Mathf.Min(20, list.Count - i);
            var p = NewPacket(5 + n * 29, GlobalTargets.Others);
            p.Packet.WriteByte((byte)Kind.Bins);
            p.Packet.WriteInt(n);
            foreach (var b in list.Skip(i).Take(n))
            {
                p.Packet.WriteFloat(b.Pos.x);
                p.Packet.WriteFloat(b.Pos.y);
                p.Packet.WriteFloat(b.Pos.z);
                p.Packet.WriteByte((byte)b.Size);
                p.Packet.WriteFloat(b.Fill);
                p.Packet.WriteFloat(b.Heat);
                p.Packet.WriteFloat(b.Done);
                p.Packet.WriteFloat(b.Ready);
            }
            Send(p);
        }
    }

    public override void Read(UdpPacket packet, BoltConnection from)
    {
        var kind = (Kind)packet.ReadByte();
        if (kind == Kind.Toss) return;
        if (kind == Kind.Throw)
        {
            var who = packet.ReadULong();
            var origin = new Vector3(packet.ReadFloat(), packet.ReadFloat(), packet.ReadFloat());
            var aim = new Vector3(packet.ReadFloat(), packet.ReadFloat(), packet.ReadFloat());
            var n = packet.ReadInt();
            var water = packet.ReadByte() == 1;
            var seed = packet.ReadInt();
            if (who != Me) Pot.Remote(origin, aim, Mathf.Abs(n), n < 0, water, seed);
            if (!BoltNetwork.isClient) Throw(who, origin, aim, n, water, seed, GlobalTargets.Others);
            return;
        }
        if (kind == Kind.Back)
        {
            if (BoltNetwork.isClient) Bins.Back((Kind)packet.ReadByte(), packet.ReadInt());
            return;
        }
        if (kind is Kind.State or Kind.Bins)
        {
            if (!BoltNetwork.isClient) return;
            var n = packet.ReadInt();
            for (var i = 0; i < n; i++)
                if (kind == Kind.State) Soil.Apply(new Vector3(packet.ReadFloat(), 0, packet.ReadFloat()), packet.ReadFloat(), packet.ReadFloat());
                else Bins.Apply(new Vector3(packet.ReadFloat(), packet.ReadFloat(), packet.ReadFloat()), packet.ReadByte(), packet.ReadFloat(), packet.ReadFloat(), packet.ReadFloat(), packet.ReadFloat());
            return;
        }
        if (BoltNetwork.isClient) return;
        Handle(kind, new Vector3(packet.ReadFloat(), packet.ReadFloat(), packet.ReadFloat()), packet.ReadInt(), from);
    }
}
