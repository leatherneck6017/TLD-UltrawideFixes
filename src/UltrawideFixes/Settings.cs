using System;
using System.IO;
using System.Reflection;
using ModSettings;
using UnityEngine;

namespace UltrawideFixes
{
    internal enum FovMode { Off, Match169, Custom }

    internal class UltrawideFixesSettings : JsonModSettings
    {
        // keep the json in Mods/UltrawideFixes instead of the Mods root
        public UltrawideFixesSettings() : base(Path.Combine("UltrawideFixes", "UltrawideFixes")) { }

        [Section("General")]
        [Name("Enable")]
        [Description("Turns the whole mod on or off. Off puts the hand camera back exactly how the game had it.")]
        public bool enabled = true;

        [Section("Hand camera FOV")]
        [Name("FOV mode")]
        [Description("Off leaves the game's hand camera FOV alone. Match 16:9 uses the vertical FOV the hand camera would have on a 16:9 screen, so held items aren't zoomed in on ultrawide. Custom uses the vertical FOV set below.")]
        [Choice("Off", "Match 16:9", "Custom")]
        public FovMode fovMode = FovMode.Match169;

        [Name("Custom vertical FOV")]
        [Description("Vertical FOV for the hand camera in Custom mode. Higher shows more of the hands and makes them look smaller.")]
        [Slider(10f, 120f, 111, NumberFormat = "{0:F0}")]
        public float customFov = 50f;

        [Name("Aspect override")]
        [Description("Advanced. The aspect ratio the game used when it worked out the hand camera FOV, for Match 16:9 mode. 0 reads it from the game's saved resolution. Try 2.4 if items are still bigger than on 16:9.")]
        [Slider(0f, 6f, 121, NumberFormat = "{0:F2}")]
        public float aspectOverride = 0f;

        [Section("Hands offset")]
        [Name("Offset X (right)")]
        [Description("Moves held items right (positive) or left (negative), in meters. The default depends on your screen's aspect ratio: 0 on 16:9 or narrower, and up to 0.3 on 32:9, so the hands sit about where they do on a 16:9 screen. It follows your screen until you change it yourself.")]
        [Slider(-0.3f, 0.3f, 121, NumberFormat = "{0:F3}")]
        public float offsetX = 0.3f;

        [Name("Offset Y (up)")]
        [Description("Moves held items up (positive) or down (negative), in meters.")]
        [Slider(-0.3f, 0.3f, 121, NumberFormat = "{0:F3}")]
        public float offsetY = 0f;

        [Name("Offset Z (forward)")]
        [Description("Pushes held items away from you (positive) or pulls them closer (negative), in meters.")]
        [Slider(-0.3f, 0.3f, 121, NumberFormat = "{0:F3}")]
        public float offsetZ = 0f;

        [Name("Mirror offset for left-hand items")]
        [Description("Moves left-hand items, like the crank lamp, to the left instead of the right when using the X offset.")]
        public bool mirrorLeftHand = true;

        [Name("Blend offset while aiming")]
        [Description("Fades the offset out as you aim down sights and back in when you lower the weapon, following the game's own aim zoom. Keeps the sights lined up with the center of the screen. Turn off only if you want the offset to stay on while aiming.")]
        public bool blendOffsetWhileAiming = true;

        [Section("Menus")]
        [Name("Center menus")]
        [Description("On ultrawide screens, keeps the ESC menus (PAUSE, OPTIONS and the pages in them) inside a centered 16:9-wide area instead of hugging the screen edges. Does nothing on 16:9 or narrower screens.")]
        public bool centerMenus = true;

        [Section("Compatibility")]
        [Name("Fix crank lamp arms")]
        [Description("Cleans up after the crank lamp mod's arm animation once you stop cranking, so your hands don't stay out of place and throw off aiming afterward. Does nothing if that mod isn't installed.")]
        public bool fixCrankLampArms = true;

        [Section("Diagnostics")]
        [Name("Log key")]
        [Description("Logs the screen, camera and hand camera values to the MelonLoader log. Handy to send along when something looks off.")]
        public KeyCode diagKey = KeyCode.P;

        protected override void OnChange(FieldInfo field, object oldValue, object newValue)
        {
            // fields already hold the new value here, so the preview is live
            HandCamera.RequestRefresh();
            MenuCenter.RequestRescan();
        }
    }

    internal static class Settings
    {
        internal static UltrawideFixesSettings s;

        public static void OnLoad()
        {
            Directory.CreateDirectory(Path.Combine(MelonLoader.Utils.MelonEnvironment.ModsDirectory, "UltrawideFixes"));
            bool existed = File.Exists(Path.Combine(MelonLoader.Utils.MelonEnvironment.ModsDirectory, "UltrawideFixes", "UltrawideFixes.json"));
            try
            {
                s = new UltrawideFixesSettings();
            }
            catch (Exception e)
            {
                // an unreadable json would leave us with no settings, so start fresh
                MelonLoader.MelonLogger.Warning("Couldn't read UltrawideFixes.json, resetting to defaults: " + e.GetBaseException().Message);
                File.Delete(Path.Combine(MelonLoader.Utils.MelonEnvironment.ModsDirectory, "UltrawideFixes", "UltrawideFixes.json"));
                s = new UltrawideFixesSettings();
            }
            AspectDefaults.Init(existed);
            // F8 is the game's debug screenshot key, so the old default moves to P once
            if (existed && s.diagKey == KeyCode.F8 && !AspectDefaults.LogKeyMigrated)
            {
                s.diagKey = KeyCode.P;
                MelonLoader.MelonLogger.Msg("Log key changed from F8 to P, since F8 takes a debug screenshot in the game.");
            }
            AspectDefaults.MarkLogKeyMigrated();
            s.AddToModSettings("Ultrawide Fixes");
            // write the file now so the options exist even if the game gets killed
            s.Save();
        }
    }
}
