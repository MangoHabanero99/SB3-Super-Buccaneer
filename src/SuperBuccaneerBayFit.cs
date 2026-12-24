// Bay loads of Aryx's weapon pack on our turning door (1.3.8, pilot: "Add all four"). The pack hangs them for other bays, 4 to 31 cm short of our door; each is moved up against it.
// One line a load: the pack's prefab and the move in metres. Measured and checked by the editor's StorePackBay (5 mm from the door); measure again when the pack is updated.
using System;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    public static class BayFit
    {
        public static readonly (string prefab, float up)[] Moves =
        {
            ("Aryx_SmallCruiseMissile1_Octo_Internal", .263f),   // AGM-76 Atlatl x8
            ("Aryx_FastAGM1_Internal_x6", .306f),                // AGM-27 Pyre x6
            ("Aryx_GlideBomb400_Double_Internal", .166f),        // PGM-400LR x2
            ("Aryx_Wep_TuskoN_single internal", .030f),          // Tusko-N x1
        };

        // The load is the object between the door and the store; it is set, not added to, so any number of calls ends in the same place.
        public static void Seat(Component[] stores, Transform door)
        {
            foreach (var s in stores)
                for (var t = s ? s.transform : null; t && t != door; t = t.parent)
                {
                    int i = Array.FindIndex(Moves, m => t.name == m.prefab + "(Clone)"); if (i < 0) continue;
                    var p = t.localPosition; if (p.y != Moves[i].up) t.localPosition = new Vector3(p.x, Moves[i].up, p.z);
                    break;
                }
        }
    }
}