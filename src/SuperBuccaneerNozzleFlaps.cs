// SB-3 variable F-4 nozzle (pilot, 2026-12-21: "redesign the engine nozzle. Since it is afterburning, it should have variable
// nozzle size and let's go for the look that the F4 nozzles have", "in MIL throttle we would just make the nozzle hole smaller
// and expand it fully for AB", "match the same scaling of hole size we did for A-55B"). Blender S2.A v.115: each engine has 16
// flaps and 16 seals on their own hinges ("<Side> nozzle flap hinge NN" / "seal hinge NN"), modelled closed (the dry / MIL exit).
// A port of the A-55B's A55BNozzlePetals with the pilot's schedule: closed on dry power, opening reheatOpen x the reheat stage's
// own smoothed afterburnerAmount (as the plume reads it), so the exit grows x1.35 from MIL to full reheat as the A-55B's does.
// Each hinge turns about its local X; openSign is measured by the editor. A nozzle section shot off keeps its last pose (its
// node's parent changes; in Complex Physics the sections leave the root at spawn, so leaving the root is not the test).
// Drawing only: every frame while the aircraft is near enough to be seen (Systems.VisualNear), else every 0.5 s.
// Serialized fields: Unity objects, primitives, Unity structs and arrays only. Game types by reflection.
using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    public sealed class NozzleFlaps : MonoBehaviour
    {
        public Systems systems;
        public Component[] nozzles = new Component[0];     // JetNozzle per engine (Port, Starboard)
        public Transform[] owners = new Transform[0];      // "<Side> nozzle section" per engine
        public Transform[] hinges = new Transform[0];      // every flap and seal hinge of every engine
        public int[] engineOf = new int[0];
        public Quaternion[] rest = new Quaternion[0];      // local rotation at the modelled (closed) pose
        public float[] openSign = new float[0];            // +1 or -1: the local X turn that opens it
        // 1.4.5: the shipped plane has the petals as a few meshes with an "open" shape (editor, DrawMerge.Opening) and no hinges
        public SkinnedMeshRenderer[] shapes = new SkinnedMeshRenderer[0]; public int[] shapeEngine = new int[0];      // full at reheatOpen
        public float reheatOpen = 19.46f;                  // deg at full reheat (Blender: the largest opening clear of the fuselage)
        // exit inner radius at the closed pose and its growth per degree, per engine (editor measurement); the plume's width
        // follows ExitScale
        public float[] exitRadius = new float[0], exitRadiusPerDegree = new float[0];

        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        FieldInfo fStages, fAmount;
        Transform[] ownerParents;
        float[] shown;
        float nextSlow;
        bool failed;

        public float Opening(float reheat) => reheatOpen * Mathf.Clamp01(reheat);

        // the exit's size now over its size at the closed pose, for engine e (1 before the first step)
        public float ExitScale(int e)
        {
            if (shown == null || e < 0 || e >= shown.Length || float.IsNaN(shown[e]) || e >= exitRadius.Length || exitRadius[e] <= 0f) return 1f;
            return (exitRadius[e] + exitRadiusPerDegree[e] * shown[e]) / exitRadius[e];
        }

        // how far engine e's exit is open, 0 (dry / MIL) to 1 (full reheat)

        void Update()
        {
            if (failed || nozzles.Length == 0) return;
            if (systems && !systems.VisualNear && Time.time < nextSlow) return;
            nextSlow = Time.time + .5f;
            try { Step(); }
            catch (Exception e) { failed = true; Debug.LogWarning("[Buccaneer] nozzle flaps stopped: " + e.Message); }
        }

        public void Step()
        {
            if (shown == null || shown.Length != nozzles.Length)
            {
                shown = new float[nozzles.Length]; for (int i = 0; i < shown.Length; i++) shown[i] = float.NaN;
                ownerParents = new Transform[owners.Length];
                for (int i = 0; i < owners.Length; i++) ownerParents[i] = owners[i] ? owners[i].parent : null;
            }
            for (int e = 0; e < nozzles.Length; e++)
            {
                var nz = nozzles[e]; if (!nz) continue;
                if (e < owners.Length && (!owners[e] || owners[e].parent != ownerParents[e])) continue;   // shot off: last pose
                fStages = fStages ?? nz.GetType().GetField("afterburners", Any);
                var stages = FastRead.Object(fStages, nz) as IList;
                float reheat = 0f;
                if (stages != null && stages.Count > 0 && stages[0] != null)
                {
                    fAmount = fAmount ?? stages[0].GetType().GetField("afterburnerAmount", Any);
                    reheat = FastRead.Float(fAmount, stages[0], 0f);
                }
                float deg = Opening(reheat);
                if (!float.IsNaN(shown[e]) && Mathf.Abs(deg - shown[e]) < .02f) continue;
                shown[e] = deg;
                for (int i = 0; i < shapes.Length; i++) if (shapeEngine[i] == e && shapes[i]) shapes[i].SetBlendShapeWeight(0, 100f * Mathf.Clamp01(deg / Mathf.Max(reheatOpen, .01f)));
                for (int i = 0; i < hinges.Length; i++)
                    if (engineOf[i] == e && hinges[i]) hinges[i].localRotation = rest[i] * Quaternion.AngleAxis(openSign[i] * deg, Vector3.right);
            }
        }
    }
}
