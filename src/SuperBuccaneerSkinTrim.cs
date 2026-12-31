// Skins with a metal / gloss map of their own (maskFor), and the Bare Metal skin's trim (pilot, 2026-12-30): black where every other skin shows bare metal (intake rings, wing leading edges)
// and on the grey canopy frame: those pieces are not on the skin's texture. The A-55B's way (A55BLivery.maskFor). No Harmony: twice a second it looks at which livery the game
// put on the skin (UnitPart.SetLivery writes `_Livery` on each skin's own copy of the material) and changes things only when that differs.
// On the aircraft's root (SuperBuccaneerAtlasGate.Configure). Serialized: Unity objects, ints and arrays of them; the parts leave the root in flight, so nothing is searched for here.
using UnityEngine;

namespace SuperBuccaneerS1A
{
    public sealed class SkinTrim : MonoBehaviour
    {
        public Texture2D livery, sharedMask;                  // Bare Metal, for the black trim; the metal / gloss map of every skin without a line in maskFor
        public string[] maskFor = new string[0];              // one line per skin with a metal / gloss map of its own: its texture's name, the map
        public Texture2D[] masks = new Texture2D[0];
        public Renderer[] skins = new Renderer[0];            // every renderer with the skin in slot 0
        public Renderer[] trims = new Renderer[0];            // one line per slot that turns black: renderer, slot, its usual material
        public int[] slots = new int[0];
        public Material[] usual = new Material[0];
        public Material black;
        static readonly int LiveryId = Shader.PropertyToID("_Livery"), MetallicId = Shader.PropertyToID("_Metallic");
        Texture last; float next; bool on;

        internal Texture Shown => last;                       // for FactionMarks

        void Update()
        {
            if (Time.unscaledTime < next) return;
            next = Time.unscaledTime + .5f;
            foreach (var skin in skins)
            {
                if (!skin) continue;                          // shot away: the next one knows
                var shown = skin.sharedMaterial ? skin.sharedMaterial.GetTexture(LiveryId) : null;
                if (shown == last) return;
                last = shown; Show(Is(shown));
                return;
            }
        }

        bool Is(Texture t) => t && t.name == livery.name;     // by name, as the A-55B does

        Texture2D MaskOf(Texture t) { int i = t ? System.Array.IndexOf(maskFor, t.name) : -1; return i < 0 ? sharedMask : masks[i]; }

        public void Show(bool bare)
        {
            foreach (var skin in skins)
            {
                var m = skin ? skin.sharedMaterial : null;    // the game's own copy; the shared asset's livery has no line, so it is never written
                if (!m) continue;
                var mask = MaskOf(m.GetTexture(LiveryId)); if (m.GetTexture(MetallicId) != mask) m.SetTexture(MetallicId, mask);
            }
            if (bare == on) return;
            on = bare;
            for (int i = 0; i < trims.Length; i++)
            {
                if (!trims[i]) continue;
                var all = trims[i].sharedMaterials; all[slots[i]] = bare ? black : usual[i]; trims[i].sharedMaterials = all;
            }
        }
    }
}
