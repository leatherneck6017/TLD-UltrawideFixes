using System;
using System.IO;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;

namespace UltrawideFixes
{
    // Offset X was tuned to 0.3 on 32:9. The hand camera is matched to 16:9 vertically, so a sideways camera move shifts
    // the hands by the same pixels at any aspect, while the screen gets wider with the aspect. Keeping the same spot on
    // screen relative to the edges means the shift, and so the offset, grows in proportion to how much wider than 16:9
    // the screen is: 0 at 16:9 or narrower, 0.3 at 32:9. The other settings don't depend on the aspect.
    internal static class AspectDefaults
    {
        internal const float OffsetXAt329 = 0.3f;
        private const float Aspect329 = 32f / 9f;
        private const float SliderStep = 0.005f;
        private const float Tolerance = 0.0006f;

        private static string Path_ => Path.Combine(MelonEnvironment.ModsDirectory, "UltrawideFixes", "UltrawideFixes.defaults");
        private static bool auto = true, hadSettingsFile, loaded;
        private static float lastAuto = float.NaN, lastAspect = -1f;
        private static int nextCheck;

        internal static float OffsetXFor(float aspect)
        {
            float t = Mathf.Clamp01((aspect - HandCamera.Aspect169) / (Aspect329 - HandCamera.Aspect169));
            return Mathf.Round(OffsetXAt329 * t / SliderStep) * SliderStep;
        }

        // called after the settings are loaded, before they're saved
        private static bool logKeyMigrated;
        internal static bool LogKeyMigrated => logKeyMigrated;

        internal static void MarkLogKeyMigrated()
        {
            if (logKeyMigrated) return;
            logKeyMigrated = true;
            WriteState();
        }

        internal static void Init(bool settingsFileExisted)
        {
            hadSettingsFile = settingsFileExisted;
            try
            {
                if (File.Exists(Path_))
                {
                    foreach (string line in File.ReadAllLines(Path_))
                    {
                        if (line.StartsWith("logKeyMigrated=")) logKeyMigrated = line.Substring(15).Trim() == "1";
                        if (line.StartsWith("auto=")) auto = line.Substring(5).Trim() != "0";
                        if (line.StartsWith("offsetX=") && float.TryParse(line.Substring(8).Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v)) lastAuto = v;
                    }
                }
            }
            catch (Exception e) { MelonLogger.Warning("Couldn't read UltrawideFixes.defaults: " + e.Message); }
        }

        private static void WriteState()
        {
            try
            {
                File.WriteAllText(Path_, "auto=" + (auto ? "1" : "0") + "\nlogKeyMigrated=" + (logKeyMigrated ? "1" : "0") + "\n" +
                    (float.IsNaN(lastAuto) ? "" : "offsetX=" + lastAuto.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + "\n"));
            }
            catch (Exception e) { MelonLogger.Warning("Couldn't write UltrawideFixes.defaults: " + e.Message); }
        }

        // runs about once a second. An untouched Offset X follows the screen's aspect, a changed one is left alone.
        internal static void Update()
        {
            var s = Settings.s;
            if (s == null || Time.frameCount < nextCheck) return;
            nextCheck = Time.frameCount + 60;
            float aspect = HandCamera.GameAspect();
            // a change made in the menu counts as soon as it's seen, even if it's later changed back
            if (loaded && auto && !float.IsNaN(lastAuto) && Mathf.Abs(s.offsetX - lastAuto) > Tolerance)
            {
                auto = false;
                WriteState();
            }
            if (aspect <= 0.1f || Mathf.Abs(aspect - lastAspect) < 0.001f) return;
            lastAspect = aspect;
            float want = OffsetXFor(aspect);
            float cur = s.offsetX;

            if (!loaded)
            {
                loaded = true;
                // settings from before this feature: only the old fixed default counts as untouched
                if (float.IsNaN(lastAuto))
                {
                    if (!hadSettingsFile) auto = true;
                    else auto = auto && Mathf.Abs(cur - OffsetXAt329) < Tolerance;
                }
                else if (auto && Mathf.Abs(cur - lastAuto) > Tolerance) auto = false;
            }
            else if (auto && !float.IsNaN(lastAuto) && Mathf.Abs(cur - lastAuto) > Tolerance)
            {
                // changed in the menu, or canceled back to something else
                auto = false;
            }

            if (auto && Mathf.Abs(cur - want) > Tolerance)
            {
                s.offsetX = want;
                s.Save();
                MelonLogger.Msg("Offset X default for aspect " + aspect.ToString("F2") + ": " + want.ToString("F3"));
            }
            if (auto) lastAuto = want;
            WriteState();
        }
    }
}
