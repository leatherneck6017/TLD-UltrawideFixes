using System;
using System.Collections.Generic;
using HarmonyLib;
using System.Reflection;
using Il2Cpp;
using MelonLoader;
using UnityEngine;

namespace UltrawideFixes
{
    // Keeps the ESC menus inside a centered 16:9-wide area on ultrawide screens. Every time the game
    // positions a left- or right-side UIAnchor under a menu panel, the anchor is moved sideways by the
    // margin right after, so it's never drawn at the edge. Top, bottom and center anchors, stretched
    // backgrounds and anything attached to another widget are left alone.
    internal static class MenuCenter
    {
        private const float ScanInterval = 0.25f;
        private static bool warnedModSettings;
        private const float SummaryDelay = 1f;
        private const float Wide = 16f / 9f;

        private class Entry
        {
            public UIAnchor anchor;
            public string panel;
            public int dir;
            public float lastX;
            public float shiftWorld;
        }

        // an object next to a moved anchor that the game or another mod places in code, like the ModSettings scrollbar
        private class Follower
        {
            public Transform t;
            public Entry source;
            public bool init;
            public float baseX, lastX;
        }

        private class Open
        {
            public float since;
        }

        private static readonly Dictionary<int, Entry> entries = new Dictionary<int, Entry>();
        private static readonly Dictionary<int, string> panelOf = new Dictionary<int, string>();
        // the anchors behind panelOf and tried, so destroyed ones can be pruned
        private static readonly Dictionary<int, UIAnchor> panelAnchors = new Dictionary<int, UIAnchor>();
        private static readonly Dictionary<int, UIAnchor> triedAnchors = new Dictionary<int, UIAnchor>();
        private static readonly Dictionary<int, Follower> followers = new Dictionary<int, Follower>();
        private static readonly Dictionary<string, Open> open = new Dictionary<string, Open>();
        private static float nextScan;
        private static bool lastOn;
        private static float lastMargin;
        private static string lastError = "";

        internal static bool On
        {
            get { var s = Settings.s; return s != null && s.enabled && s.centerMenus; }
        }

        internal static void RequestRescan() { nextScan = 0f; }

        private static string PanelName(UIAnchor a)
        {
            int id = a.GetInstanceID();
            string name = null;
            // instance ids can be reused after an anchor is destroyed, so only trust an entry made for this anchor
            if (panelAnchors.TryGetValue(id, out var cached) && Same(cached, a) && panelOf.TryGetValue(id, out var cachedName)) return cachedName;
            if (a.GetComponentInParent<Panel_PauseMenu>() != null) name = "Panel_PauseMenu";
            else if (a.GetComponentInParent<Panel_OptionsMenu>() != null) name = "Panel_OptionsMenu";
            else if (a.GetComponentInParent<Panel_Badges>() != null) name = "Panel_Badges";
            else if (a.GetComponentInParent<Panel_Credits>() != null) name = "Panel_Credits";
            // an object that's switched off might not find its panel yet, so only remember a miss for active ones
            if (name != null || a.gameObject.activeInHierarchy) { panelOf[id] = name; panelAnchors[id] = a; }
            else { panelOf.Remove(id); panelAnchors.Remove(id); }
            return name;
        }

        private static Camera UiCamera(UIAnchor a)
        {
            var cam = a.uiCamera;
            if (cam == null) cam = NGUITools.FindCameraForLayer(a.gameObject.layer);
            return cam;
        }

        // screen pixels between the screen edge and the 16:9 area, 0 when the screen isn't wider than 16:9
        private static float Margin(Camera cam)
        {
            float m = (cam.pixelWidth - cam.pixelHeight * Wide) * 0.5f;
            return m > 1f ? m : 0f;
        }

        private static int Direction(UIAnchor.Side side)
        {
            switch (side)
            {
                case UIAnchor.Side.Left:
                case UIAnchor.Side.TopLeft:
                case UIAnchor.Side.BottomLeft: return 1;
                case UIAnchor.Side.Right:
                case UIAnchor.Side.TopRight:
                case UIAnchor.Side.BottomRight: return -1;
                default: return 0;
            }
        }

        // runs right after the game positions an anchor (from Start, LateUpdate and screen size changes)
        internal static void OnAnchorApplied(UIAnchor a)
        {
            int id = a.GetInstanceID();
            entries.TryGetValue(id, out var e);
            if (!On)
            {
                if (e != null) e.shiftWorld = 0f;
                return;
            }
            string panel = PanelName(a);
            if (panel == null) return;
            int dir = Direction(a.side);
            // anchors tied to another object follow it, and stretched ones are backgrounds
            if (dir == 0 || a.container != null || a.widgetContainer != null || a.GetComponent<UIStretch>() != null) return;
            var cam = UiCamera(a);
            if (cam == null) return;
            float margin = Margin(cam);
            var t = a.transform;
            if (e == null)
            {
                e = new Entry { anchor = a, panel = panel, dir = dir, lastX = float.NaN };
                entries[id] = e;
            }
            // the game recalculates the position from scratch each time, so it only needs shifting when it actually did
            Vector3 p = t.position;
            if (!float.IsNaN(e.lastX) && Mathf.Abs(p.x - e.lastX) < 1e-4f && e.shiftWorld != 0f) { SyncFollowersOf(e); return; }
            float worldPerPixel = cam.ScreenToWorldPoint(new Vector3(1f, 0f, 0f)).x - cam.ScreenToWorldPoint(Vector3.zero).x;
            e.shiftWorld = dir * margin * worldPerPixel;
            if (e.shiftWorld == 0f) { e.lastX = float.NaN; SyncFollowersOf(e); return; }
            t.position = new Vector3(p.x + e.shiftWorld, p.y, p.z);
            e.lastX = t.position.x;
            SyncFollowersOf(e);
        }

        internal static void Update()
        {
            bool on = On;
            try
            {
                if (on != lastOn)
                {
                    lastOn = on;
                    Reapply();
                }
                if (!on)
                {
                    open.Clear();
                    RestoreFollowers();
                    return;
                }
                FollowAll();
                bool full = Time.unscaledTime >= nextScan;
                if (full)
                {
                    nextScan = Time.unscaledTime + ScanInterval;
                    UpdateFollowers();
                    ReapplyIfResized();
                }
                foreach (var name in PanelNames)
                {
                    var panel = GetPanel(name);
                    if (panel == null || !SafeEnabled(panel)) { open.Remove(name); continue; }
                    if (!open.TryGetValue(name, out var o)) open[name] = o = new Open { since = Time.unscaledTime };
                    // every frame for the first second after opening, then 4 times a second
                    if (full || Time.unscaledTime - o.since < SummaryDelay) Discover(panel);
                }
                if (full) Prune();
                lastError = "";
                return;
            }
            catch (Exception ex)
            {
                string err = ex.GetBaseException().Message;
                if (err != lastError) MelonLogger.Warning("Menus: " + err);
                lastError = err;
            }
        }

        // the game only positions an anchor when it thinks it moved, so give any it never positioned a first go
        private static void Discover(Panel_Base panel)
        {
            foreach (var a in panel.transform.GetComponentsInChildren<UIAnchor>(false))
            {
                if (a == null || !a.enabled || !a.mStarted) continue;
                int id = a.GetInstanceID();
                if (entries.ContainsKey(id) || AlreadyTried(id, a)) continue;
                tried.Add(id);
                triedAnchors[id] = a;
                if (Direction(a.side) == 0) continue;
                try { a.ApplyUpdatedPosition(); }
                catch { }
            }
        }

        private static readonly HashSet<int> tried = new HashSet<int>();

        // same native object, even if it's wrapped again or has been destroyed
        private static bool Same(UIAnchor x, UIAnchor y)
        {
            if (ReferenceEquals(x, y)) return true;
            if (ReferenceEquals(x, null) || ReferenceEquals(y, null)) return false;
            return x.Pointer == y.Pointer;
        }

        private static bool AlreadyTried(int id, UIAnchor a)
        {
            if (!tried.Contains(id)) return false;
            triedAnchors.TryGetValue(id, out var prev);
            if (!Same(prev, a))
            {
                tried.Remove(id);
                triedAnchors.Remove(id);
                return false;
            }
            return true;
        }
        private static readonly string[] PanelNames = { "Panel_PauseMenu", "Panel_OptionsMenu", "Panel_Badges", "Panel_Credits" };

        private static Panel_Base GetPanel(string name)
        {
            try
            {
                switch (name)
                {
                    case "Panel_PauseMenu": return InterfaceManager.GetPanel<Panel_PauseMenu>();
                    case "Panel_OptionsMenu": return InterfaceManager.GetPanel<Panel_OptionsMenu>();
                    case "Panel_Badges": return InterfaceManager.GetPanel<Panel_Badges>();
                    case "Panel_Credits": return InterfaceManager.GetPanel<Panel_Credits>();
                }
            }
            catch { }
            return null;
        }

        private static bool SafeEnabled(Panel_Base p) { try { return p.IsEnabled(); } catch { return false; } }

        // have the game position every known menu anchor again, which also runs our shift (or removes it)
        private static void Reapply()
        {
            foreach (var e in entries.Values)
            {
                var a = e.anchor;
                if (a == null || !a.mStarted) continue;
                try { a.ApplyUpdatedPosition(); }
                catch { }
            }
        }

        private static void ReapplyIfResized()
        {
            foreach (var e in entries.Values)
            {
                if (e.anchor == null) continue;
                var cam = UiCamera(e.anchor);
                if (cam == null) return;
                float m = Margin(cam);
                if (Mathf.Abs(m - lastMargin) > 0.5f)
                {
                    lastMargin = m;
                    Reapply();
                }
                return;
            }
        }

        private static void UpdateFollowers()
        {
            foreach (var e in entries.Values)
            {
                if (e.anchor == null) continue;
                FindFollowers(e);
            }
        }

        // look beside a moved anchor for a scrollbar that something placed by hand
        private static void FindFollowers(Entry e)
        {
            {
                var parent = e.anchor.transform.parent;
                if (parent == null) return;
                for (int i = 0; i < parent.childCount; i++)
                {
                    var c = parent.GetChild(i);
                    if (c == e.anchor.transform || c.name.IndexOf("scrollbar", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var own = c.GetComponent<UIAnchor>();
                    if (own != null && Direction(own.side) != 0) continue;
                    int id = c.GetInstanceID();
                    if (followers.ContainsKey(id)) continue;
                    followers[id] = new Follower { t = c, source = e };
                }
            }
        }

        private static void SyncFollowersOf(Entry e)
        {
            if (e.anchor == null) return;
            FindFollowers(e);
            foreach (var f in followers.Values)
                if (f.source == e) Follow(f);
        }

        // called when the MOD SETTINGS page is switched on, before it's drawn
        internal static void OnModSettingsShown(Transform page)
        {
            if (!On || page == null || page.parent == null) return;
            try
            {
                foreach (var e in entries.Values)
                {
                    if (e.anchor == null) continue;
                    var p = e.anchor.transform.parent;
                    if (p == page || p == page.parent || e.anchor.transform == page) SyncFollowersOf(e);
                }
                // the page's anchors may not have been positioned by the game yet, so give them a go
                foreach (var a in page.GetComponentsInChildren<UIAnchor>(false))
                    if (a != null && a.enabled && a.mStarted && Direction(a.side) != 0 && !entries.ContainsKey(a.GetInstanceID())) a.ApplyUpdatedPosition();
            }
            catch (Exception ex) { if (!warnedModSettings) { warnedModSettings = true; MelonLogger.Warning("Menus (mod settings): " + ex.GetBaseException().Message); } }
        }

        // these are placed once in code, so the shift is kept on top of whatever local position they were given
        private static void FollowAll()
        {
            foreach (var f in followers.Values)
            {
                Follow(f);
            }
        }

        private static void Follow(Follower f)
        {
            {
                if (f.t == null || f.source == null || f.t.parent == null) return;
                float scale = f.t.parent.lossyScale.x;
                if (Mathf.Abs(scale) < 1e-6f) return;
                var lp = f.t.localPosition;
                if (!f.init || Mathf.Abs(lp.x - f.lastX) > 1e-3f) { f.baseX = lp.x; f.init = true; }
                float want = f.baseX + f.source.shiftWorld / scale;
                f.lastX = want;
                if (Mathf.Abs(lp.x - want) > 1e-4f) f.t.localPosition = new Vector3(want, lp.y, lp.z);
            }
        }

        private static void RestoreFollowers()
        {
            foreach (var f in followers.Values)
            {
                if (f.t == null || !f.init) continue;
                try { var lp = f.t.localPosition; f.t.localPosition = new Vector3(f.baseX, lp.y, lp.z); } catch { }
            }
            followers.Clear();
        }

        private static void Prune()
        {
            List<int> dead = null;
            foreach (var kv in entries)
                if (kv.Value.anchor == null) (dead ??= new List<int>()).Add(kv.Key);
            if (dead != null) foreach (int id in dead) entries.Remove(id);
            dead = null;
            foreach (var kv in followers)
                if (kv.Value.t == null) (dead ??= new List<int>()).Add(kv.Key);
            if (dead != null) foreach (int id in dead) followers.Remove(id);
            dead = null;
            foreach (var kv in panelAnchors)
                if (kv.Value == null) (dead ??= new List<int>()).Add(kv.Key);
            if (dead != null) foreach (int id in dead) { panelAnchors.Remove(id); panelOf.Remove(id); }
            dead = null;
            foreach (var kv in triedAnchors)
                if (kv.Value == null) (dead ??= new List<int>()).Add(kv.Key);
            if (dead != null) foreach (int id in dead) { triedAnchors.Remove(id); tried.Remove(id); }
        }

        // one line for the P dump: the setting, how many anchors and followers are tracked, and which supported panels are open
        internal static string Describe()
        {
            var s = Settings.s;
            string r = "setting " + (s != null && s.centerMenus ? "on" : "off") + ", anchors seen " + entries.Count + ", followers " + followers.Count + ", ";
            string openPanels = "";
            foreach (var name in PanelNames)
            {
                var p = GetPanel(name);
                if (p == null || !SafeEnabled(p)) continue;
                openPanels += (openPanels.Length > 0 ? ", " : "") + name.Substring("Panel_".Length);
            }
            r += openPanels.Length > 0 ? "open " + openPanels : "none open";
            if (lastError.Length > 0) r += ", last error " + lastError;
            return r;
        }
    }

    [HarmonyPatch(typeof(UIAnchor), "ApplyUpdatedPosition")]
    internal static class UIAnchorApplyPatch
    {
        private static bool warnedAnchor;

        private static void Postfix(UIAnchor __instance)
        {
            try { MenuCenter.OnAnchorApplied(__instance); }
            catch (Exception e) { if (!warnedAnchor) { warnedAnchor = true; MelonLogger.Warning("Menus (anchor): " + e.GetBaseException().Message); } }
        }
    }

    internal static class ModSettingsShownPatch
    {
        internal static void Install(HarmonyLib.Harmony harmony)
        {
            try
            {
                Type t = AccessTools.TypeByName("ModSettings.ModSettingsGUI");
                MethodInfo m = t != null ? AccessTools.Method(t, "OnEnable") : null;
                if (m == null) { MelonLogger.Warning("Menus: couldn't find the ModSettings page, its scrollbar will only be moved by the regular check."); return; }
                harmony.Patch(m, postfix: new HarmonyMethod(typeof(ModSettingsShownPatch), nameof(Postfix)));
            }
            catch (Exception e) { MelonLogger.Warning("Menus: couldn't hook the ModSettings page: " + e.GetBaseException().Message); }
        }

        private static void Postfix(Component __instance)
        {
            MenuCenter.OnModSettingsShown(__instance.transform);
        }
    }
}
