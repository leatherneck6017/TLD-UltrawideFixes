using System;
using Il2Cpp;
using Il2CppTLD.SaveState;
using MelonLoader;
using UnityEngine;

namespace UltrawideFixes
{
    internal static class HandCamera
    {
        internal const float Aspect169 = 16f / 9f;

        [ThreadStatic] private static bool bypass;
        internal static bool Bypass => bypass;

        internal static int HookHits;

        private static bool refreshRequested;
        private static Camera cam;
        private static int lookupCooldown;
        private static int weaponFrames;
        private static bool fallbackLogged;
        private static (bool, FovMode, float, float) lastFovSettings;

        internal static float LastAimBlend;
        internal static float LastOffsetScale = 1f;

        internal static float LastGameAimBlend;

        private const float FallbackZoomTime = 0.25f;
        private static float smoothedFovBlend;
        private static IntPtr smoothedWeapon;
        private static int lastSmoothFrame = -1;

        // 0 at the hip, 1 fully aimed, read from PlayerAnimation (works for the rifle and bow)
        private static float GameAimBlend(PlayerAnimation pa)
        {
            try
            {
                if (pa == null) return 0f;
                return Mathf.Clamp01(pa.GetAimingZoomBlend());
            }
            catch { return 0f; }
        }

        // where the current weapon's target vertical FOV sits between its cached hip and aimed values
        private static float FovAimBlend(vp_FPSWeapon w)
        {
            try
            {
                if (w == null) return 0f;
                float unz = w.m_UnzoomedFieldOfView;
                float zoom = w.m_ZoomedFieldOfView;
                float cur = w.RenderingFieldOfViewVertical;
                if (unz <= 0f || zoom <= 0f || Mathf.Abs(unz - zoom) < 0.5f) return 0f;
                return Mathf.Clamp01(Mathf.InverseLerp(unz, zoom, cur));
            }
            catch { return 0f; }
        }

        // seconds to slide the offset out while the revolver is raised to aim, and back in while it's lowered
        private const float StateAimInTime = 0.15f;
        private const float ShortClipLength = 1f;
        private const float StateAimOutTime = 0.25f;
        private static float stateBlend;
        private static IntPtr stateWeapon;
        private static int lastStateFrame = -1;

        internal static float LastAnimStateTime;
        internal static float LastAnimStateLength;

        // the revolver doesn't drive the PlayerAnimation blend, but its target FOV still moves from hip to aimed
        private static float AimBlend(vp_FPSWeapon w, PlayerAnimation pa)
        {
            LastGameAimBlend = GameAimBlend(pa);
            float target = FovAimBlend(w);
            SmoothFovBlend(target, w);
            ReadAimState(pa);
            // every weapon uses every signal, so no per-weapon classification decides which ones count
            UpdateStateBlend(w);
            float blend = Mathf.Max(stateBlend, smoothedFovBlend);
            float result = Mathf.Clamp01(Mathf.Max(LastGameAimBlend, blend));
            if (w != null && FollowsAimCurve(w) && PeakUsable(w.m_FPSMeshId))
            {
                // the animation itself moves the gun to the center, and the state flags and FOV get there well before it does
                result = FollowAimCurve(w);
            }
            result = GateByState(result);
            return result;
        }

        // Weapons whose aim animation drives PlayerAnimation.GetAimingZoomBlend (an object's local y that the clip animates
        // from 0 to 1) follow it exactly, since that's the same motion that slides the gun to the center. Others are learned
        // the first time the value moves while aiming, and the revolver never moves it so it keeps using the other signals.
        private static readonly HashSet<FPSMeshID> curveWeapons = new HashSet<FPSMeshID> { FPSMeshID.Rifle, FPSMeshID.Bow, FPSMeshID.FlareGun };
        // the flare gun's curve only reaches 0.5 when fully aimed, so it's scaled by its peak
        private static readonly Dictionary<FPSMeshID, float> curvePeaks = new Dictionary<FPSMeshID, float> { { FPSMeshID.FlareGun, 0.5f } };
        private const float MinCurvePeak = 0.1f;
        private const int CurveFlatFrames = 4;
        private static float curveBlend;
        private static IntPtr curveWeapon;
        private static int lastCurveFrame = -1, curveFlat, curveLastFrame = -1;
        private static float curvePrevRaw;
        private static bool curveHeld;

        private static bool IsAimState(PlayerAnimation.State st)
        {
            return st == PlayerAnimation.State.ToAiming || st == PlayerAnimation.State.Aiming
                || st == PlayerAnimation.State.FromAiming || st == PlayerAnimation.State.Firing;
        }

        private static bool FollowsAimCurve(vp_FPSWeapon w)
        {
            FPSMeshID id = w.m_FPSMeshId;
            if (IsAimState(aimState) && LastGameAimBlend > 0.05f) curveWeapons.Add(id);
            return curveWeapons.Contains(id);
        }

        private static float CurvePeak(FPSMeshID id)
        {
            float p;
            return curvePeaks.TryGetValue(id, out p) ? p : 1f;
        }

        // a learned peak under 0.1 means the curve barely moves, so the old max-of-signals is used instead
        private static bool PeakUsable(FPSMeshID id)
        {
            float p;
            return !curvePeaks.TryGetValue(id, out p) || p >= MinCurvePeak;
        }

        // follows the curve scaled by its peak on the way in, and eases down on release in case the curve drops straight to 0
        private static float FollowAimCurve(vp_FPSWeapon w)
        {
            FPSMeshID mesh = w.m_FPSMeshId;
            IntPtr id = w.Pointer;
            bool switched = id != curveWeapon;
            curveWeapon = id;
            int frame = Time.frameCount;
            bool newFrame = frame != lastCurveFrame;
            lastCurveFrame = frame;
            float raw = LastGameAimBlend;
            bool holding = aimState == PlayerAnimation.State.Aiming || aimState == PlayerAnimation.State.Firing;

            // while held in aim, count frames where the curve isn't rising, and learn the peak once it settles
            if (!holding || switched) { curveFlat = 0; curveHeld = false; curvePrevRaw = raw; }
            else if (newFrame && frame != curveLastFrame)
            {
                curveLastFrame = frame;
                if (raw > curvePrevRaw + 0.002f) curveFlat = 0;
                else if (curveFlat < 1000) curveFlat++;
                curvePrevRaw = raw;
                if (curveFlat >= CurveFlatFrames && mesh != FPSMeshID.FlareGun && aimState == PlayerAnimation.State.Aiming)
                {
                    float known;
                    bool had = curvePeaks.TryGetValue(mesh, out known);
                    // the settled value is the peak; a tiny one means the curve barely moves and the old signals are used
                    if (!had || (raw >= MinCurvePeak && raw > known + 0.001f) || (raw < MinCurvePeak && known >= MinCurvePeak))
                    {
                        curvePeaks[mesh] = raw;
                    }
                }
            }
            if (holding && curveFlat >= CurveFlatFrames) curveHeld = true;
            if (!holding && aimState == PlayerAnimation.State.ToAiming) curveHeld = false;

            float peak = CurvePeak(mesh);
            float target = Mathf.Clamp01(raw / Mathf.Max(peak, MinCurvePeak));
            // once the curve has settled while aiming, it's fully centered even if the peak is off
            if (curveHeld && holding) target = 1f;

            if (switched) curveBlend = target;
            else if (target >= curveBlend) curveBlend = target;
            else if (newFrame) curveBlend = Mathf.MoveTowards(curveBlend, target, Time.unscaledDeltaTime / StateAimOutTime);
            return Mathf.Clamp01(curveBlend);
        }

        private static PlayerAnimation.State aimState = PlayerAnimation.State.Showing;

        private static void ReadAimState(PlayerAnimation pa)
        {
            aimState = PlayerAnimation.State.Showing;
            try { aimState = pa.GetState(); } catch { }
            ReadAnimProgress(pa);
        }

        // follows PlayerAnimation's state: ToAiming while raising, Aiming when aimed, FromAiming while lowering
        private static void UpdateStateBlend(vp_FPSWeapon w)
        {
            IntPtr id = w != null ? w.Pointer : IntPtr.Zero;
            PlayerAnimation.State st = aimState;
            bool switched = id != stateWeapon;
            stateWeapon = id;
            bool newFrame = Time.frameCount != lastStateFrame;
            lastStateFrame = Time.frameCount;
            float dt = newFrame && !switched ? Time.unscaledDeltaTime : 0f;

            if (st == PlayerAnimation.State.Aiming || st == PlayerAnimation.State.Firing)
            {
                // the raise is finished, so the revolver should already be centered
                stateBlend = 1f;
                return;
            }

            if (st == PlayerAnimation.State.ToAiming)
            {
                if (switched) stateBlend = 0f;
                float progress;
                // a short clip on layer 0 while raising is the raise itself, so follow its progress
                if (LastAnimStateLength > 0f && LastAnimStateLength < ShortClipLength && LastAnimStateTime >= 0f)
                {
                    progress = Mathf.Clamp01(LastAnimStateTime);
                }
                else
                {
                    progress = stateBlend + dt / StateAimInTime;
                }
                // never go backward during the raise
                stateBlend = Mathf.Clamp01(Mathf.Max(stateBlend, progress));
                return;
            }

            if (switched) stateBlend = 0f;
            else stateBlend = Mathf.MoveTowards(stateBlend, 0f, dt / StateAimOutTime);
        }

        // layer 0 progress, used to follow the revolver's raise while it's brought up to aim
        private static void ReadAnimProgress(PlayerAnimation pa)
        {
            try
            {
                var anim = pa.m_Animator;
                var info = anim.GetCurrentAnimatorStateInfo(0);
                LastAnimStateTime = info.normalizedTime;
                LastAnimStateLength = info.length;
            }
            catch { }
        }

        // the revolver's target FOV jumps on release, so ease the FOV blend toward it over the weapon's zoom time
        private static void SmoothFovBlend(float target, vp_FPSWeapon w)
        {
            IntPtr id = w != null ? w.Pointer : IntPtr.Zero;
            if (id != smoothedWeapon)
            {
                smoothedWeapon = id;
                smoothedFovBlend = target;
            }
            else if (Time.frameCount != lastSmoothFrame)
            {
                float duration = FallbackZoomTime;
                try { if (w != null && w.RenderingZoomDamping > 0.01f) duration = w.RenderingZoomDamping; } catch { }
                smoothedFovBlend = Mathf.MoveTowards(smoothedFovBlend, target, Time.unscaledDeltaTime / duration);
            }
            lastSmoothFrame = Time.frameCount;
        }

        private static float gatedBlend;
        private static int lastGateFrame = -1;
        private const float GateCloseTime = 0.15f;

        // aim blends only count while aiming or lowering from aim; while holstering or drawing, ease back to the full offset
        private static float GateByState(float blend)
        {
            bool open = aimState == PlayerAnimation.State.ToAiming || aimState == PlayerAnimation.State.Aiming
                || aimState == PlayerAnimation.State.FromAiming || aimState == PlayerAnimation.State.Firing;
            if (open)
            {
                gatedBlend = blend;
            }
            else if (Time.frameCount != lastGateFrame)
            {
                gatedBlend = Mathf.MoveTowards(gatedBlend, 0f, Time.unscaledDeltaTime / GateCloseTime);
            }
            lastGateFrame = Time.frameCount;
            return gatedBlend;
        }

        internal static void RequestRefresh() => refreshRequested = true;

        // aspect the game used for its horizontal to vertical conversion (saved resolution)
        internal static float GameAspect()
        {
            float o = Settings.s != null ? Settings.s.aspectOverride : 0f;
            if (o > 0.1f) return o;
            try
            {
                var state = SettingsState.Instance;
                if (state != null && state.m_Resolution.height > 0)
                    return (float)state.m_Resolution.width / state.m_Resolution.height;
            }
            catch { }
            return Screen.height > 0 ? (float)Screen.width / Screen.height : Aspect169;
        }

        internal static float Adjust(float gameVertical)
        {
            var s = Settings.s;
            if (s == null || !s.enabled) return gameVertical;
            switch (s.fovMode)
            {
                case FovMode.Custom:
                    return Mathf.Clamp(s.customFov, 1f, 170f);
                case FovMode.Match169:
                    // same horizontal FOV, 16:9 aspect: tan(v/2) scales with aspect
                    float scale = GameAspect() / Aspect169;
                    if (Mathf.Abs(scale - 1f) < 0.001f) return gameVertical;
                    float half = Mathf.Tan(gameVertical * 0.5f * Mathf.Deg2Rad) * scale;
                    return Mathf.Clamp(2f * Mathf.Atan(half) * Mathf.Rad2Deg, 1f, 170f);
                default:
                    return gameVertical;
            }
        }

        internal static void OnGameVerticalFov(ref float result)
        {
            HookHits++;
            result = Adjust(result);
        }

        // the game's own value, without our adjustment
        internal static float RawVertical(vp_FPSWeapon w)
        {
            bypass = true;
            try { return w.RenderingFieldOfViewVertical; }
            finally { bypass = false; }
        }

        internal static vp_FPSCamera FpsCamera()
        {
            try { return GameManager.GetVpFPSCamera(); }
            catch { return null; }
        }

        internal static Camera WeaponCamera()
        {
            if (cam != null) return cam;
            if (lookupCooldown-- > 0) return null;
            lookupCooldown = 30;
            var fps = FpsCamera();
            if (fps != null) cam = fps.GetWeaponCamera();
            return cam;
        }

        internal static vp_FPSWeapon CurrentWeapon()
        {
            var fps = FpsCamera();
            return fps != null ? fps.m_CurrentWeapon : null;
        }

        private static PlayerAnimation PlayerAnimationComponent()
        {
            try { return GameManager.GetPlayerAnimationComponent(); }
            catch { return null; }
        }

        internal static void OnLateUpdate()
        {
            var s = Settings.s;
            if (s == null) return;
            Camera c = WeaponCamera();
            if (c == null) return;

            ApplyOffset(c, s);

            // menu changes that were canceled revert without a callback, so watch for them too
            var now = (s.enabled, s.fovMode, s.customFov, s.aspectOverride);
            if (now != lastFovSettings)
            {
                lastFovSettings = now;
                refreshRequested = true;
            }

            if (refreshRequested)
            {
                refreshRequested = false;
                RefreshFov();
            }
            else if (s.enabled && s.fovMode != FovMode.Off && HookHits == 0)
            {
                // the getter hook never fired, so set the camera ourselves
                var w = CurrentWeapon();
                if (w != null && ++weaponFrames > 120)
                {
                    if (!fallbackLogged)
                    {
                        fallbackLogged = true;
                        Melon<UltrawideFixesMod>.Logger.Warning("FOV getter hook hasn't fired, setting the hand camera FOV every frame instead (aim zoom won't blend).");
                    }
                    c.fieldOfView = Adjust(RawVertical(w));
                }
            }
        }

        private static void ApplyOffset(Camera c, UltrawideFixesSettings s)
        {
            Transform t = c.transform;
            var w = CurrentWeapon();
            TrackItemChange(w);
            // moving the camera one way moves the hands the other way. The game keeps this camera at local zero,
            // so always compute from zero instead of a remembered position that another item's animation could have moved.
            float aim = AimBlend(w, PlayerAnimationComponent());
            aim = SettleAim(aim);
            LastAimBlend = aim;
            float scale = s.blendOffsetWhileAiming ? 1f - aim : 1f;
            LastOffsetScale = scale;
            Vector3 offset = new Vector3(s.offsetX, s.offsetY, s.offsetZ) * scale;
            // left-hand items sit on the other side, so mirror the sideways offset for them
            offset.x *= HandSide(w);
            Vector3 want = s.enabled ? -offset : Vector3.zero;
            Vector3 cur = t.localPosition;
            if ((cur - want).sqrMagnitude > 1e-12f) t.localPosition = want;
        }

        // after a switch, keep the blend at 0 until the new weapon has been shown for a few frames without aiming
        private static float SettleAim(float aim)
        {
            if (settled) return aim;
            if (Time.frameCount >= settleUntil) settled = true;
            return settled ? aim : 0f;
        }

        private static float lastHandSide = 1f;

        private static readonly HashSet<FPSMeshID> leftHandOnly = new HashSet<FPSMeshID> { FPSMeshID.FlashlightCrankLamp };

        // -1 for right-hand (or both hands), +1 for left-hand only
        private static float HandSide(vp_FPSWeapon w)
        {
            try
            {
                // mid-switch there is no weapon, so keep the side of the item being put away
                if (w == null) return lastHandSide;
                bool mirror = leftHandOnly.Contains(w.m_FPSMeshId) && (Settings.s == null || Settings.s.mirrorLeftHand);
                lastHandSide = mirror ? -1f : 1f;
                return lastHandSide;
            }
            catch { return lastHandSide; }
        }

        // diagnostic only, built for the P dump
        internal static string DescribeHand()
        {
            try
            {
                var w = CurrentWeapon();
                // mid-switch there is no weapon, so the side of the item being put away is what's applied
                bool mirror = w != null ? leftHandOnly.Contains(w.m_FPSMeshId) && (Settings.s == null || Settings.s.mirrorLeftHand) : lastHandSide < 0f;
                return mirror ? "X mirrored (left hand)" : "X normal";
            }
            catch { return "unknown"; }
        }

        // blends are per weapon, so start them fresh whenever the held item changes
        private static void TrackItemChange(vp_FPSWeapon w)
        {
            IntPtr item = IntPtr.Zero;
            try
            {
                var pm = GameManager.GetPlayerManagerComponent();
                var gi = pm != null ? pm.m_ItemInHands : null;
                if (gi != null) item = gi.Pointer;
            }
            catch { }
            IntPtr weapon = w != null ? w.Pointer : IntPtr.Zero;
            if (item == lastItem && weapon == lastWeaponSeen) return;
            lastItem = item;
            lastWeaponSeen = weapon;
            smoothedFovBlend = 0f;
            stateBlend = 0f;
            smoothedWeapon = IntPtr.Zero;
            stateWeapon = IntPtr.Zero;
            // the new weapon's aim signals can be stale while it's drawn, so hold the full offset for a moment
            settleUntil = Time.frameCount + SettleFrames;
            settled = false;
        }

        private const int SettleFrames = 10;
        private static int settleUntil = -1;
        private static bool settled = true;

        private static IntPtr lastItem;
        private static IntPtr lastWeaponSeen;

        // drops the weapon's cached FOVs and snaps the camera, so slider changes show up right away (even while paused)
        private static void RefreshFov()
        {
            try
            {
                foreach (var w in UnityEngine.Object.FindObjectsOfType<vp_FPSWeapon>(true))
                {
                    w.m_UnzoomedFieldOfView = -1f;
                    w.m_ZoomedFieldOfView = -1f;
                }
                var cur = CurrentWeapon();
                if (cur != null) cur.SnapZoom();
            }
            catch (Exception e)
            {
                Melon<UltrawideFixesMod>.Logger.Warning("Couldn't refresh the hand camera FOV: " + e.GetBaseException().Message);
            }
        }
    }
}
