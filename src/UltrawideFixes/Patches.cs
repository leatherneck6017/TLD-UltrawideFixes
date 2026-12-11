using HarmonyLib;
using Il2Cpp;

namespace UltrawideFixes
{
    // The game builds the hand camera's vertical FOV in this getter (from RenderingFieldOfView and the
    // screen aspect) and feeds it to the camera in UpdateZoom/SnapZoom, so adjusting the result here
    // keeps the aim zoom blending consistent and avoids fighting the game every frame.
    [HarmonyPatch(typeof(vp_FPSWeapon), nameof(vp_FPSWeapon.RenderingFieldOfViewVertical), MethodType.Getter)]
    internal static class VerticalFovPatch
    {
        private static void Postfix(ref float __result)
        {
            if (HandCamera.Bypass) return;
            HandCamera.OnGameVerticalFov(ref __result);
        }
    }
}
