using System;
using Il2Cpp;
using Il2CppTLD.SaveState;
using MelonLoader;
using UnityEngine;

namespace UltrawideFixes
{
    internal static class Diagnostics
    {
        private static void Safe(MelonLogger.Instance log, string label, Func<string> f)
        {
            try { log.Msg(label + ": " + f()); }
            catch (Exception e) { log.Warning(label + " failed: " + e.GetBaseException().Message); }
        }

        private static string HeldItemName()
        {
            var pm = GameManager.GetPlayerManagerComponent();
            var gi = pm != null ? pm.m_ItemInHands : null;
            return gi != null ? gi.name : "none";
        }

        internal static void Dump(MelonLogger.Instance log)
        {
            log.Msg("---- Ultrawide Fixes diagnostics ----");
            var s = Settings.s;
            Safe(log, "Screen", () =>
            {
                string r = Screen.width + "x" + Screen.height + ", aspect " + ((float)Screen.width / Screen.height).ToString("F3") + ", mode " + Screen.fullScreenMode;
                var state = SettingsState.Instance;
                if (state == null) return r;
                var saved = state.m_Resolution;
                return r + ", saved " + saved.width + "x" + saved.height + ", options FOV " + state.m_FieldOfView;
            });
            Safe(log, "Mod settings", () => s == null ? "none" : "enabled " + s.enabled + ", mode " + s.fovMode + ", custom " + s.customFov + ", offset " + s.offsetX + "/" + s.offsetY + "/" + s.offsetZ + ", aspect override " + s.aspectOverride);
            Safe(log, "Cameras", () =>
            {
                var main = GameManager.GetMainCamera();
                string r = "main " + (main != null ? "fov " + main.fieldOfView.ToString("F2") + ", aspect " + main.aspect.ToString("F3") : "none");
                var wc = HandCamera.WeaponCamera();
                if (wc == null) return r + ", weapon none";
                Vector3 p = wc.transform.localPosition;
                return r + ", weapon fov " + wc.fieldOfView.ToString("F2") + ", localPos (" + p.x.ToString("F3") + ", " + p.y.ToString("F3") + ", " + p.z.ToString("F3") + ")";
            });
            Safe(log, "Current weapon", () =>
            {
                var w = HandCamera.CurrentWeapon();
                if (w == null) return "none, item " + HeldItemName();
                return w.name + ", item " + HeldItemName() + ", vertical FOV game " + HandCamera.RawVertical(w).ToString("F2") + ", with mod " + w.RenderingFieldOfViewVertical.ToString("F2");
            });
            Safe(log, "Aim", () =>
            {
                var pa = GameManager.GetPlayerAnimationComponent();
                return "used " + HandCamera.LastAimBlend.ToString("F3") + ", offset scale " + HandCamera.LastOffsetScale.ToString("F3")
                    + (pa != null ? ", state " + pa.GetState() + ", IsAiming " + pa.IsAiming() : "");
            });
            Safe(log, "Hand", HandCamera.DescribeHand);
            Safe(log, "Menus", MenuCenter.Describe);
            if (CrankLampFix.Installed) Safe(log, "Crank lamp", CrankLampFix.Describe);
            log.Msg("FOV getter hook hits " + HandCamera.HookHits);
            log.Msg("---- end ----");
        }
    }
}
