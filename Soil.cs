using Bolt;
using HarmonyLib;
using Sons.Atmosphere;
using Sons.Environment;
using Sons.Gameplay;
using Sons.Gameplay.Gardening;
using Sons.Weapon;
using TheForest.Utils;
using TheForest.World;
using UnityEngine;

namespace GardenBeds;

public class Patch
{
    public GardenPlot Plot;
    public Renderer Dirt;
    public Vector3 Pos;
    public float Wet, Rich, Yaw;
    public int Shown = -1;
    public bool Growing;
}

public static class Soil
{
    public const float Day = 86400, RichDays = 5, Sip = 125, CatcherReach = 4.5f;
    static readonly List<Patch> Patches = new();
    static readonly List<RainCatcher> Catchers = new();
    static readonly HashSet<string> Errors = new();
    static MaterialPropertyBlock _block;
    static float _next, _last = -1;

    public static float Now => (float)TimeOfDayHolder.GetTimeOfDay().ToSeconds();

    public static float Flat(Vector3 d) => d.x * d.x + d.z * d.z;

    public static Patch Near(Vector3 pos, float reach)
    {
        Patch best = null;
        var min = reach * reach;
        foreach (var p in Patches)
        {
            var d = Flat(p.Pos - pos);
            if (d < min && p.Plot) (min, best) = (d, p);
        }

        return best;
    }

    static Patch Get(Vector3 pos, bool add)
    {
        Patch best = null;
        var min = 0.12f;
        foreach (var p in Patches)
        {
            var d = Flat(p.Pos - pos);
            if (d < min) (min, best) = (d, p);
        }
        if (best == null && add) Patches.Add(best = new Patch { Pos = pos });
        return best;
    }

    public static void Track(GardenPlot plot)
    {
        var root = plot.transform.parent;
        var p = Get(root.position, true);
        if (p.Plot && p.Plot.Pointer == plot.Pointer) return;
        p.Plot = plot;
        p.Pos = root.position;
        p.Yaw = root.eulerAngles.y;
        p.Dirt = root.Find("Dirt")?.GetComponent<Renderer>();
        p.Shown = -1;
    }

    public static void Clear()
    {
        Patches.Clear();
        Catchers.Clear();
        _last = -1;
    }

    public static void Tick()
    {
        if (Time.time < _next) return;
        _next = Time.time + 5;
        if (Patches.Count == 0 || !World.Ready) return;
        try
        {
            var now = Now;
            Grow(now, !BoltNetwork.isClient);
            if (!World.Ds) foreach (var p in Patches) Show(p, now);
        }
        catch (Exception e)
        {
            if (Errors.Add(e.Message)) RedLoader.RLog.Error("[GardenBeds] " + e);
        }
    }

    static void Grow(float now, bool host)
    {
        var dt = _last < 0 || now < _last || now - _last > Day ? 0 : now - _last;
        _last = now;
        var rain = host && WeatherSystem.Instance && WeatherSystem.Instance.IsRaining;
        var winter = SeasonsManager.ActiveSeason == SeasonsManager.Season.Winter;
        Catchers.RemoveAll(c => !c);
        Patches.RemoveAll(p => !p.Plot && p.Wet < now && p.Rich < now);
        var changed = new List<Patch>();
        foreach (var p in Patches)
        {
            var plot = p.Plot;
            if (!plot) continue;
            if (host && p.Wet < now + Day * 0.75f && (rain && Open(p) || p.Wet <= now && plot._isGrowing && Irrigate(p)))
            {
                p.Wet = now + Day;
                changed.Add(p);
            }
            if (winter) plot._pauseGrowth = p.Rich <= now && Open(p);
            if (dt <= 0 || !plot._isGrowing || plot._pauseGrowth) continue;
            var extra = Mathf.Clamp(p.Wet - (now - dt), 0, dt);
            if (extra <= 0) continue;
            if (host) plot._growTimeSecondsRemaining -= extra;
            plot._visualGrowTimeSecondsRemaining = Mathf.Max(0, plot._visualGrowTimeSecondsRemaining - extra);
        }
        if (host) Net.Event.Share(changed);
    }

    static bool Open(Patch p) => !Physics.Raycast(p.Pos + Vector3.up * 2.5f, Vector3.up, 40, ~0, QueryTriggerInteraction.Ignore);

    static bool Irrigate(Patch p)
    {
        foreach (var c in Catchers)
        {
            if (c._isFrozen || c._currentVolume < Sip || Flat(c.transform.position - p.Pos) > CatcherReach * CatcherReach) continue;
            c.RemoveWaterVolume(Sip, out _);
            return true;
        }
        return Trough(p.Pos);
    }

    // A Water Wells trough nearby waters a bed too (when that mod is installed). Looked up once, by name.
    static System.Func<Vector3, float, bool> _trough;
    static bool _troughLooked;

    static bool Trough(Vector3 at)
    {
        if (!_troughLooked)
        {
            _troughLooked = true;
            foreach (var a in System.AppDomain.CurrentDomain.GetAssemblies())
                if (a.GetName().Name == "WaterWells" && a.GetType("WaterWells.Troughs")?.GetMethod("TryDraw", new[] { typeof(Vector3), typeof(float) }) is { } mi)
                    _trough = (System.Func<Vector3, float, bool>)System.Delegate.CreateDelegate(typeof(System.Func<Vector3, float, bool>), mi);
        }
        try { return _trough != null && _trough(at, CatcherReach); }
        catch { _trough = null; return false; }
    }

    static void Show(Patch p, float now)
    {
        if (!p.Dirt) return;
        var wet = Mathf.CeilToInt(Mathf.Clamp01((p.Wet - now) / Day) * 3);
        var rich = Mathf.CeilToInt(Mathf.Clamp01((p.Rich - now) / (2 * Day)) * 3);
        if (wet * 4 + rich == p.Shown) return;
        p.Shown = wet * 4 + rich;
        var mat = p.Dirt.sharedMaterial;
        var c = mat.GetColor("_BaseColor");
        var (w, r) = (wet / 3f, rich / 3f);
        c = new Color(c.r * Mathf.Lerp(1, 0.6f, w) * Mathf.Lerp(1, 0.62f, r), c.g * Mathf.Lerp(1, 0.58f, w) * Mathf.Lerp(1, 0.5f, r), c.b * Mathf.Lerp(1, 0.56f, w) * Mathf.Lerp(1, 0.4f, r), c.a);
        _block ??= new MaterialPropertyBlock();
        p.Dirt.GetPropertyBlock(_block);
        _block.SetColor("_BaseColor", c);
        _block.SetFloat("_Smoothness", Mathf.Lerp(mat.GetFloat("_Smoothness"), 0.85f, w));
        p.Dirt.SetPropertyBlock(_block);
    }

    static List<Patch> Targets(Vector3 at, int n)
    {
        var picked = new List<Patch>();
        if (Near(at, 1.5f) is not { } start) return picked;
        var now = Now;
        var open = new List<Patch> { start };
        var seen = new HashSet<Patch> { start };
        var step = Beds.Pitch * 1.5f;
        while (open.Count > 0 && picked.Count < n)
        {
            var p = open.OrderBy(x => x.Wet > now + Day * 0.5f).ThenBy(x => Flat(x.Pos - at)).First();
            open.Remove(p);
            picked.Add(p);
            foreach (var q in Patches)
                if (q.Plot && !seen.Contains(q) && Flat(q.Pos - p.Pos) < step * step && Flat(q.Pos - at) < 12)
                {
                    seen.Add(q);
                    open.Add(q);
                }
        }
        return picked;
    }

    static void Pour(float volume)
    {
        if (volume < Sip / 2 || !LocalPlayer.MainCamTr) return;
        var cam = LocalPlayer.MainCamTr;
        if (!Physics.Raycast(cam.position, cam.forward, out var hit, 5, ~0, QueryTriggerInteraction.Ignore)) return;
        if (Near(hit.point, 1.5f) == null) return;
        Net.Event.Ask(Net.Kind.Water, hit.point, Mathf.Max(1, Mathf.RoundToInt(volume / Sip)));
    }

    [HarmonyPatch(typeof(FlaskController), nameof(FlaskController.OnDumpOut))]
    static class PourFlask
    {
        static void Prefix(FlaskController __instance, out float __state) => __state = LocalPlayer.IsInMidAction ? 0 : __instance._module?.CurrentVolume ?? 0;
        static void Postfix(float __state) => Poured(__state);
    }

    static void Poured(float volume)
    {
        if (volume > 0 && LocalPlayer.IsInMidAction) Pour(volume);
    }

    public static void Handle(Net.Kind kind, Vector3 at, int n)
    {
        var now = Now;
        var changed = new List<Patch>();
        switch (kind)
        {
            case Net.Kind.Till:
                Beds.Till(at, n / 100f);
                return;
            case Net.Kind.Water:
                foreach (var p in Targets(at, Mathf.Clamp(n, 1, 64)))
                {
                    p.Wet = now + Day;
                    changed.Add(p);
                }
                break;
            case Net.Kind.Compost:
                if (Near(at, 0.5f) is { } c)
                {
                    c.Rich = Mathf.Min(Mathf.Max(c.Rich, now) + Mathf.Clamp(n, 1, 50) * Day / 2, now + RichDays * Day);
                    changed.Add(c);
                }
                break;
            case Net.Kind.Fill:
                if (Near(at, 0.3f) is { } f && f.Plot.IsEmpty()) Beds.Fill(f);
                return;
            case Net.Kind.Hello:
                changed.AddRange(Patches.Where(p => p.Wet > now || p.Rich > now));
                break;
        }
        if (!World.Ds) foreach (var p in changed) Show(p, now);
        Net.Event.Share(changed);
    }

    public static void Apply(Vector3 pos, float wet, float rich)
    {
        var p = Get(pos, true);
        p.Wet = wet;
        p.Rich = rich;
        if (LocalPlayer.IsInWorld) Show(p, Now);
    }

    [HarmonyPatch(typeof(RainCatcher), nameof(RainCatcher.OnEnable))]
    static class OnCatcher
    {
        static void Postfix(RainCatcher __instance)
        {
            if (!Catchers.Exists(c => c && c.Pointer == __instance.Pointer)) Catchers.Add(__instance);
        }
    }

    [HarmonyPatch(typeof(PickUp), nameof(PickUp.Collect))]
    static class OnHarvest
    {
        static void Prefix(PickUp __instance, out (int Item, int Seed) __state)
        {
            __state = default;
            // (The bonus goes to the player who picks it, on their own game: never on a dedicated server.)
            if (World.Ds || !LocalPlayer.Inventory || __instance._isCollected || Patches.Count == 0 || __instance.GetComponentInParent<GardenPlot>() is not { } plot || !plot._plantData) return;
            if (Get(plot.transform.parent.position, false) is not { } p || p.Rich <= Now || !p.Plot || p.Plot.Pointer != plot.Pointer) return;
            var whole = plot._plantData.GetHarvestType == GardenPlotPlantGrowthData.HarvestType.EntirePlant;
            __state = (__instance._itemId, whole || UnityEngine.Random.value < 0.25f ? plot._plantData._seedItemId : 0);
        }

        static void Postfix(PickUp __instance, (int Item, int Seed) __state)
        {
            if (__state.Item == 0 || !__instance._isCollected) return;
            LocalPlayer.Inventory.AddItem(__state.Item, 1, true, false, null);
            if (__state.Seed != 0) LocalPlayer.Inventory.AddItem(__state.Seed, 1, true, false, null);
        }
    }

    public class Data
    {
        public List<float[]> Patches = new();
        public List<float[]> Composters = new();
    }

    public static Data Save()
    {
        var now = Now;
        return new Data { Patches = Patches.Where(p => p.Wet > now || p.Rich > now).Select(p => new[] { p.Pos.x, p.Pos.y, p.Pos.z, p.Wet, p.Rich }).ToList(), Composters = Bins.Save() };
    }

    public static void Load(Data data)
    {
        if (BoltNetwork.isClient) return;
        Bins.Load(data?.Composters);
        foreach (var e in data?.Patches ?? new List<float[]>())
            if (e.Length == 5)
            {
                var p = Get(new Vector3(e[0], e[1], e[2]), true);
                p.Wet = e[3];
                p.Rich = e[4];
                p.Shown = -1;
            }
    }
}
