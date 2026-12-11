using MelonLoader;
using Il2Cpp;
using UnityEngine;

namespace UltrawideFixes
{
    public class UltrawideFixesMod : MelonMod
    {
        private static readonly System.Collections.Generic.HashSet<string> warned = new System.Collections.Generic.HashSet<string>();

        // these run every frame, so a repeating error is only reported once
        private void WarnOnce(string where, System.Exception e)
        {
            if (warned.Add(where)) LoggerInstance.Warning(where + ": " + e.GetBaseException().Message);
        }

        public override void OnInitializeMelon()
        {
            Settings.OnLoad();
            ModSettingsShownPatch.Install(HarmonyInstance);
            LoggerInstance.Msg("Ultrawide Fixes loaded. Press " + Settings.s.diagKey + " to write the screen and hand camera values to this log.");
        }

        public override void OnLateUpdate()
        {
            try { HandCamera.OnLateUpdate(); }
            catch (System.Exception e) { WarnOnce("LateUpdate", e); }
        }

        public override void OnUpdate()
        {
            try { AspectDefaults.Update(); }
            catch (System.Exception e) { WarnOnce("Aspect defaults", e); }
            try { MenuCenter.Update(); }
            catch (System.Exception e) { WarnOnce("Menus", e); }
            try { CrankLampFix.Update(); }
            catch (System.Exception e) { WarnOnce("Crank lamp fix", e); }
            KeyCode key = Settings.s != null ? Settings.s.diagKey : KeyCode.None;
            if (key == KeyCode.None || InputManager.instance == null) return;
            if (UIInput.selection != null) return;
            if (!InputManager.GetKeyDown(InputManager.m_CurrentContext, key)) return;
            Diagnostics.Dump(LoggerInstance);
        }
    }
}
