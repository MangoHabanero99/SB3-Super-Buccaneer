// 1.3.5 (2026-12-20): runs the SB-3 spawn hold and root realign (Systems.UpdateSpawnHold) ahead of every other script's
// FixedUpdate, so the root is back on its sections' pose before LandingGear.FixedUpdate reads the ground on the first
// physics step. Stays on a spawn preview that rides a ship. Added by Systems.Awake at runtime (nothing serialized); removes itself once the hold is over.
using UnityEngine;

namespace SuperBuccaneerS1A
{
    [DefaultExecutionOrder(-30000)]
    public sealed class SpawnRealign : MonoBehaviour
    {
        internal Systems systems;

        void Update() { if (systems) systems.CarryPreview(); }     // on a moving ship: with the deck as it is drawn

        void FixedUpdate()
        {
            if (systems && (systems.RealignPreview() || systems.CarryPreview())) return;     // the spawn menu's preview: Systems, PreviewRealignSteps
            if (!systems || systems.SpawnHoldDone) { Destroy(this); return; }
            systems.UpdateSpawnHold();
        }
    }
}
