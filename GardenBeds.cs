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
    // Only on the official RedLoader (OfficialLoader.cs): on Modstoke the mod is not registered at all.
    protected override void OnPreSupportModule() => OfficialLoader.Check("Garden Beds");

    static readonly HashSet<string> Errors = new();

    public GardenBeds() => HarmonyPatchAll = true;

    public string Name => "GardenBeds";
    public bool IncludeInPlayerSave => false;
    public Soil.Data Save() => Soil.Save();
    public void Load(Soil.Data data) => Soil.Load(data);

    bool _setup;

    public void OnBeforeLoadSave()
    {
        if (OfficialLoader.Missing) return;
        Setup();
        Hoe.Register();
    }

    protected override void OnSdkInitialized()
    {
        if (OfficialLoader.Missing) return;
        Setup();
    }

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
            // (A new game or a save picked on the death screen goes straight to the loading scene, never by the title.)
            if (s == ESonsScene.Game) return;
            World.Reset();
            Beds.Waiting.Clear();
            Soil.Clear();
            Bins.Clear();
            Pot.Clear();
            Hoe.Clear();
            Net.Clear();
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
        if (OfficialLoader.Missing) return;
        Setup();
        World.Started = true;
        Hoe.Init();
        Hoe.Restore();
        Bins.Register();
        if (BoltNetwork.isClient) Net.Event.Hello();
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

// A packet is one raw UDP datagram: never sent again when lost, and a big burst in one frame loses some. So the hello
// and anything the player already paid for (items given, compost taken or thrown) are sent again, every 2 s and at most
// 5 times, until the host answers; the host's answers that give something back are sent again until the player says
// it got them. Big answers go out a few parts per frame.
public class Net : Packets.NetEvent
{
    public enum Kind : byte { Till, Water, Compost, Hello, State, Feed, Take, Bins, Fill, Toss, Back, Throw, Ack, Done }

    const int Retries = 5, PerFrame = 20, PatchesPer = 40, BinsPer = 20;
    const float RetryAfter = 2f;

    public static readonly Net Event = new();
    public override string Id => "GardenBeds_Net";

    // Client: asks already paid for here, not answered yet: id -> the ask and how often it was sent again.
    static readonly Dictionary<int, (Kind Kind, Vector3 At, int N, int Tries)> _out = new();
    // Host: asks already done, so one sent again isn't done twice: (connection, id) -> when, and what went back.
    static readonly Dictionary<(uint, int), (float At, int Back)> _done = new();
    // Host: answers that give something back, sent again until the player says it got them.
    static readonly Dictionary<(uint, int), (BoltConnection To, Kind Kind, int N, int Tries)> _backs = new();
    static int _id, _helloAsks, _heard, _expect = -1;
    static bool _helloWait, _outWait, _backWait;

    static bool Paid(Kind kind) => kind is Kind.Feed or Kind.Take or Kind.Compost;

    public static void Clear()
    {
        _out.Clear();
        _done.Clear();
        _backs.Clear();
        _expect = -1;
    }

    // On joining: ask for the beds and bins, and ask again until all of them came.
    public void Hello()
    {
        if (!BoltNetwork.isClient) return;
        _helloAsks = 0;
        SayHello();
        if (!_helloWait) HelloRetry().RunCoro();
    }

    void SayHello()
    {
        _helloAsks++;
        _heard = 0;
        _expect = -1;
        var p = NewPacket(1, GlobalTargets.OnlyServer);
        p.Packet.WriteByte((byte)Kind.Hello);
        Send(p);
    }

    IEnumerator HelloRetry()
    {
        _helloWait = true;
        while (BoltNetwork.isClient)
        {
            yield return new WaitForSeconds(RetryAfter);
            if (!BoltNetwork.isClient || _expect >= 0 && _heard >= _expect) break;
            if (_helloAsks >= Retries)
            {
                RLog.Msg($"[GardenBeds] the host's beds didn't all arrive after {Retries} hellos ({_heard} of {(_expect >= 0 ? _expect.ToString() : "?")})");
                break;
            }
            RLog.Msg(_expect < 0 ? "[GardenBeds] no answer to hello yet: asking again" : $"[GardenBeds] got {_heard} of {_expect} parts from the host: asking again");
            SayHello();
        }
        _helloWait = false;
    }

    public void Ask(Kind kind, Vector3 at, int n)
    {
        if (!BoltNetwork.isClient)
        {
            Handle(kind, at, n, null, 0);
            return;
        }
        if (kind == Kind.Hello)
        {
            Hello();
            return;
        }
        if (!Paid(kind))
        {
            SendAsk(kind, at, n, 0);
            return;
        }
        var id = ++_id;
        _out[id] = (kind, at, n, 0);
        SendAsk(kind, at, n, id);
        if (!_outWait) AskRetry().RunCoro();
    }

    void SendAsk(Kind kind, Vector3 at, int n, int id)
    {
        var p = NewPacket(21, GlobalTargets.OnlyServer);
        p.Packet.WriteByte((byte)kind);
        p.Packet.WriteFloat(at.x);
        p.Packet.WriteFloat(at.y);
        p.Packet.WriteFloat(at.z);
        p.Packet.WriteInt(n);
        if (Paid(kind)) p.Packet.WriteInt(id);
        Send(p);
    }

    IEnumerator AskRetry()
    {
        _outWait = true;
        while (BoltNetwork.isClient && _out.Count > 0)
        {
            yield return new WaitForSeconds(RetryAfter);
            if (!BoltNetwork.isClient) break;
            foreach (var id in _out.Keys.ToList())
            {
                var a = _out[id];
                if (++a.Tries >= Retries)
                {
                    _out.Remove(id);
                    RLog.Msg($"[GardenBeds] {a.Kind} ask {id} never answered: giving it back");
                    Refund(a.Kind, a.N);
                    continue;
                }
                _out[id] = a;
                SendAsk(a.Kind, a.At, a.N, id);
            }
        }
        _outWait = false;
    }

    // The host never heard: what was paid comes back (the item given, the compost taken out, the compost thrown).
    static void Refund(Kind kind, int n)
    {
        if (kind == Kind.Compost) Pot.Back(-n);
        else Bins.Back(kind, n);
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

    // Host (or alone): does it. Returns what goes back to the one who asked.
    static int Handle(Kind kind, Vector3 at, int n)
    {
        if (kind is Kind.Feed or Kind.Take) return Bins.Handle(kind, at, n);
        Soil.Handle(kind, at, n);
        return 0;
    }

    static void Handle(Kind kind, Vector3 at, int n, BoltConnection from, int id)
    {
        if (from == null)
        {
            if (Handle(kind, at, n) is var mine and > 0) Bins.Back(kind, mine);
            return;
        }
        if (!Paid(kind))
        {
            Handle(kind, at, n);
            return;
        }
        var key = (from.ConnectionId, id);
        // An ask sent again (its answer was lost) is answered again, not done twice.
        if (!_done.TryGetValue(key, out var done))
        {
            foreach (var k in _done.Where(x => Time.time - x.Value.At > 60).Select(x => x.Key).ToList()) _done.Remove(k);
            done = (Time.time, Handle(kind, at, n));
            _done[key] = done;
            if (done.Back > 0)
            {
                _backs[key] = (from, kind, done.Back, 0);
                if (!_backWait) BackRetry().RunCoro();
            }
        }
        Back(from, kind, done.Back, id);
    }

    static void Back(BoltConnection to, Kind kind, int n, int id)
    {
        var p = Event.NewPacket(10, to);
        p.Packet.WriteByte((byte)Kind.Back);
        p.Packet.WriteByte((byte)kind);
        p.Packet.WriteInt(n);
        p.Packet.WriteInt(id);
        Event.Send(p);
    }

    static IEnumerator BackRetry()
    {
        _backWait = true;
        while (BoltNetwork.isServer && _backs.Count > 0)
        {
            yield return new WaitForSeconds(RetryAfter);
            if (!BoltNetwork.isServer) break;
            foreach (var key in _backs.Keys.ToList())
            {
                var b = _backs[key];
                if (++b.Tries >= Retries)
                {
                    _backs.Remove(key);
                    RLog.Msg($"[GardenBeds] {b.Kind} answer {key.Item2} never acknowledged");
                    continue;
                }
                _backs[key] = b;
                try { Back(b.To, b.Kind, b.N, key.Item2); }
                catch (Exception e) { _backs.Remove(key); RLog.Msg("[GardenBeds] answer not sent again: " + e.Message); }
            }
        }
        _backWait = false;
    }

    // Host: the state of some patches or bins, to everyone. A few parts per frame when there are many.
    public void Share(List<Patch> list)
    {
        if (list.Count == 0 || !BoltNetwork.isServer) return;
        SendParts(list.ToList(), new List<Bin>(), null, false).RunCoro();
    }

    public void Share(List<Bin> list)
    {
        if (list.Count == 0 || !BoltNetwork.isServer) return;
        SendParts(new List<Patch>(), list.ToList(), null, false).RunCoro();
    }

    // Ends an answer to a hello with how many parts went out, so the player can tell when one was lost.
    IEnumerator SendParts(List<Patch> patches, List<Bin> bins, BoltConnection to, bool hello)
    {
        var sent = 0;
        for (var i = 0; i < patches.Count; i += PatchesPer)
        {
            if (!BoltNetwork.isServer) yield break;
            SendPatches(patches, i, to);
            if (++sent % PerFrame == 0) yield return null;
        }
        for (var i = 0; i < bins.Count; i += BinsPer)
        {
            if (!BoltNetwork.isServer) yield break;
            SendBins(bins, i, to);
            if (++sent % PerFrame == 0) yield return null;
        }
        if (!hello || !BoltNetwork.isServer) yield break;
        var p = NewPacket(5, to);
        p.Packet.WriteByte((byte)Kind.Done);
        p.Packet.WriteInt(sent);
        Send(p);
    }

    void SendPatches(List<Patch> list, int from, BoltConnection to)
    {
        var n = Mathf.Min(PatchesPer, list.Count - from);
        var size = 5 + n * 16;
        var p = to != null ? NewPacket(size, to) : NewPacket(size, GlobalTargets.Others);
        p.Packet.WriteByte((byte)Kind.State);
        p.Packet.WriteInt(n);
        for (var i = from; i < from + n; i++)
        {
            var s = list[i];
            p.Packet.WriteFloat(s.Pos.x);
            p.Packet.WriteFloat(s.Pos.z);
            p.Packet.WriteFloat(s.Wet);
            p.Packet.WriteFloat(s.Rich);
        }
        Send(p);
    }

    void SendBins(List<Bin> list, int from, BoltConnection to)
    {
        var n = Mathf.Min(BinsPer, list.Count - from);
        var size = 5 + n * 29;
        var p = to != null ? NewPacket(size, to) : NewPacket(size, GlobalTargets.Others);
        p.Packet.WriteByte((byte)Kind.Bins);
        p.Packet.WriteInt(n);
        for (var i = from; i < from + n; i++)
        {
            var b = list[i];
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
            if (!BoltNetwork.isClient) return;
            var what = (Kind)packet.ReadByte();
            var n = packet.ReadInt();
            var id = packet.ReadInt();
            // Applied once: an answer sent again (or one that came after giving up) finds nothing waiting.
            if (_out.Remove(id) && n > 0) Bins.Back(what, n);
            var p = NewPacket(5, GlobalTargets.OnlyServer);
            p.Packet.WriteByte((byte)Kind.Ack);
            p.Packet.WriteInt(id);
            Send(p);
            return;
        }
        if (kind == Kind.Done)
        {
            var n = packet.ReadInt();
            if (!BoltNetwork.isClient || _expect >= 0 || !_helloWait) return;
            _expect = n;
            if (_heard >= n) RLog.Msg($"[GardenBeds] host's beds and bins arrived ({n} parts)");
            return;
        }
        if (kind is Kind.State or Kind.Bins)
        {
            if (!BoltNetwork.isClient) return;
            _heard++;
            var n = packet.ReadInt();
            for (var i = 0; i < n; i++)
                if (kind == Kind.State) Soil.Apply(new Vector3(packet.ReadFloat(), 0, packet.ReadFloat()), packet.ReadFloat(), packet.ReadFloat());
                else Bins.Apply(new Vector3(packet.ReadFloat(), packet.ReadFloat(), packet.ReadFloat()), packet.ReadByte(), packet.ReadFloat(), packet.ReadFloat(), packet.ReadFloat(), packet.ReadFloat());
            return;
        }
        if (BoltNetwork.isClient || from == null) return;
        if (kind == Kind.Ack)
        {
            _backs.Remove((from.ConnectionId, packet.ReadInt()));
            return;
        }
        if (kind == Kind.Hello)
        {
            SendParts(Soil.Live(), Bins.Live(), from, true).RunCoro();
            return;
        }
        var at = new Vector3(packet.ReadFloat(), packet.ReadFloat(), packet.ReadFloat());
        var count = packet.ReadInt();
        Handle(kind, at, count, from, Paid(kind) ? packet.ReadInt() : 0);
    }
}

// Bolt reports some SonsSdk packets as lost (they are raw, so Bolt never gets its own record of them) and then throws a
// NullReferenceException in EventChannel.Lost for each. The lost "packet" Bolt gets for them is null; skip those.
// Bolt's own packets go through unchanged. Several mods patching this is harmless.
[HarmonyPatch(typeof(BoltConnection), "PacketLost")]
static class SdkPacketLostFix
{
    static bool Prefix(Bolt.Packet packet) => packet != null;
}
