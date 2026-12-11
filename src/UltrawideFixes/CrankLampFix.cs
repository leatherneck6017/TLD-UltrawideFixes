using System;
using System.Reflection;
using Il2Cpp;
using MelonLoader;
using UnityEngine;

namespace UltrawideFixes
{
    // The crank lamp mod (CrankLampByEMPEROR) keeps its own PlayableGraph attached to the arm Animator
    // after cranking. This destroys it once the crank is over. Nothing here runs if that mod isn't loaded.
    internal static class CrankLampFix
    {
        private const string MelonName = "CrankLampByEMPEROR";

        private static bool looked;
        private static string version;
        private static Type arms;
        private static FieldInfo fHasGraph, fPhase, fWeight, fArms, fExit;
        private static MethodInfo mReset;
        private static IntPtr lastItem;
        private static int fixCount;
        private static int updateAtFrame = -1;

        private static void Find()
        {
            looked = true;
            foreach (var m in MelonBase.RegisteredMelons)
            {
                if (m.Info.Name != MelonName) continue;
                version = m.Info.Version;
                arms = m.MelonAssembly.Assembly.GetType("CrankLampByEMPEROR.Arms");
                break;
            }
            if (arms == null) return;
            const BindingFlags f = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            fHasGraph = arms.GetField("_hasGraph", f);
            fPhase = arms.GetField("_phase", f);
            fWeight = arms.GetField("_weight", f);
            fArms = arms.GetField("_arms", f);
            fExit = arms.GetField("_exit", f);
            mReset = arms.GetMethod("Reset", f);
            if (fHasGraph == null || fPhase == null || fWeight == null || mReset == null)
            {
                MelonLogger.Warning("Found " + MelonName + " but its arm code looks different, so the crank lamp arm fix is off.");
                arms = null;
            }
        }

        internal static void Update()
        {
            if (!looked) Find();
            if (arms == null) return;
            var s = Settings.s;
            if (s == null || !s.enabled || !s.fixCrankLampArms) { lastItem = HeldItem(); return; }

            IntPtr item = HeldItem();
            bool switched = item != lastItem;
            lastItem = item;
            bool hasGraph = (bool)fHasGraph.GetValue(null);
            int phase = (int)fPhase.GetValue(null);
            float weight = (float)fWeight.GetValue(null);

            // one evaluation a frame after a switch, once the controller has had a chance to start the new item's draw
            if (updateAtFrame >= 0 && Time.frameCount >= updateAtFrame)
            {
                updateAtFrame = -1;
                try { GameManager.GetPlayerAnimationComponent().m_Animator.Update(0f); } catch { }
            }

            if (hasGraph)
            {
                // the graph only matters while it's cranking or fading out. Once that's over, or the moment the held item
                // changes (even mid-exit), it's removed. The mod builds a new one on the next crank.
                bool ended = phase == 0 && weight <= 0.001f;
                if (switched || ended) Remove(switched);
            }
        }

        private static void Remove(bool switched)
        {
            try
            {
                var pa = GameManager.GetPlayerAnimationComponent();
                // The mod's graph is the only thing that moves the arm bones its crank clips use, and the game's controller
                // doesn't touch them. Cutting the graph mid-clip leaves them where the clip last put them, so put them where the
                // exit clip ends, the same place they'd be after a normal finish.
                var anim = (fArms != null ? fArms.GetValue(null) as Animator : null) ?? pa.m_Animator;
                var exit = fExit != null ? fExit.GetValue(null) as AnimationClip : null;
                if (anim != null && exit != null)
                {
                    exit.SampleAnimation(anim.gameObject, exit.length);
                }
                mReset.Invoke(null, null);
                fixCount++;
                // after a crank the controller needs one evaluation without the graph. During an item switch the
                // animator is mid-transition, so it gets one a frame later instead.
                if (!switched && pa.m_Animator != null) pa.m_Animator.Update(0f);
                else updateAtFrame = Time.frameCount + 1;
            }
            catch (Exception e) { MelonLogger.Warning("Crank lamp fix: " + e.GetBaseException().Message); }
        }

        private static IntPtr HeldItem()
        {
            try
            {
                var gi = GameManager.GetPlayerManagerComponent().m_ItemInHands;
                return gi != null ? gi.Pointer : IntPtr.Zero;
            }
            catch { return IntPtr.Zero; }
        }

        internal static bool Installed
        {
            get { if (!looked) Find(); return arms != null; }
        }

        // short line for the P dump, only written when the crank lamp mod is installed
        internal static string Describe()
        {
            return MelonName + " " + version + ", hasGraph " + fHasGraph.GetValue(null) + ", fixes done " + fixCount;
        }
    }
}
