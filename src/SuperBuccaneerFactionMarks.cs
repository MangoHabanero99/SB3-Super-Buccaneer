// The flying faction's logo on the skins both factions share (pilot, 2026-12-30: "give the bare metal one and all the non-faction specific skins the ability to get the
// logos like we set up for the a55b"). The A-55B's way (A55BFinMarks): thin sheets over the skin, shipped hidden, that show Unit.NetworkHQ.faction's own logo sprite, read
// from the game (nothing stock ships). They lie where our PALA and BDF skins have theirs painted, so those skins never show them. No faction (a preview): hidden.
// On the aircraft's root (SuperBuccaneerFactionMarks editor script). Polled twice a second. Serialized: Unity objects, strings and arrays of them.
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

namespace SuperBuccaneerS1A
{
    public sealed class FactionMarks : MonoBehaviour
    {
        public Renderer[] sheets = new Renderer[0];
        public Renderer[] skins = new Renderer[0];        // the skin under each sheet: hidden with it
        public string[] liveries = new string[0];         // texture names of the skins both factions fly
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"), BaseMapId = Shader.PropertyToID("_BaseMap"), BaseMapStId = Shader.PropertyToID("_BaseMap_ST");
        static readonly Dictionary<int, RenderTexture> Squares = new Dictionary<int, RenderTexture>();      // one per logo a session
        SkinTrim trim; Component unit; PropertyInfo hqOf; FieldInfo factionOf; Texture seen; bool shared, failed; UnityEngine.Object shown; RenderTexture square; float next;

        void Awake()
        {
            trim = GetComponent<SkinTrim>(); var t = Type.GetType("Unit, Assembly-CSharp"); unit = t != null ? GetComponent(t) : null; hqOf = unit ? t.GetProperty("NetworkHQ", Any) : null;
            // 0.35 lays its cloud haze before see-through things are drawn, except those on this layer; one the game moved (the loadout preview) stays
            if (Type.GetType("PhysicsLayers, Assembly-CSharp")?.GetField("PreCloud", Any)?.GetValue(null) is int layer && layer > 0 && layer < 32)
                foreach (var s in sheets) if (s && s.gameObject.layer == 0) s.gameObject.layer = layer;
        }

        void Update()
        {
            if (failed || Time.unscaledTime < next) return;
            next = Time.unscaledTime + .5f;
            try { Look(); }
            catch (Exception e) { failed = true; Show(false); Debug.LogWarning("SB-3 FactionMarks: no faction logos: " + e.Message); }
        }

        void Look()
        {
            var skin = trim ? trim.Shown : null;
            if (skin != seen) { seen = skin; shared = skin && Array.IndexOf(liveries, skin.name) >= 0; }
            Show(shared && Logo());
        }

        void Show(bool on)
        {
            for (int i = 0; i < sheets.Length; i++)
            {
                if (!sheets[i]) continue;
                bool draw = on && skins[i] && skins[i].enabled;
                if (sheets[i].enabled != draw) sheets[i].enabled = draw;
            }
        }

        bool Logo()
        {
            var hq = hqOf?.GetValue(unit, null) as UnityEngine.Object;
            if (!hq) return false;
            if (factionOf == null) factionOf = hq.GetType().GetField("faction", Any);
            var faction = factionOf?.GetValue(hq) as UnityEngine.Object;
            if (!faction) return false;
            if (faction == shown && (ReferenceEquals(square, null) || square && square.IsCreated())) return true;      // (a lost square is drawn again)
            var sprite = Picture(faction, "factionColorLogo") ?? Picture(faction, "factionGrayscaleLogo");
            if (!sprite) return false;
            Texture tex = sprite.texture; Rect r; try { r = sprite.textureRect; } catch { r = sprite.rect; }      // (a tightly packed sprite has no textureRect)
            var st = new Vector4(r.width / tex.width, r.height / tex.height, r.x / tex.width, r.y / tex.height);
            square = Square(sprite, r);
            if (square) { tex = square; st = new Vector4(1f, 1f, 0f, 0f); }
            var block = new MaterialPropertyBlock();
            foreach (var s in sheets)
            {
                if (!s) continue;
                s.GetPropertyBlock(block); block.SetTexture(BaseMapId, tex); block.SetVector(BaseMapStId, st); block.SetColor(BaseColorId, Color.white); s.SetPropertyBlock(block);
            }
            shown = faction;
            return true;
        }

        static Sprite Picture(UnityEngine.Object faction, string field) { var s = faction.GetType().GetField(field, Any)?.GetValue(faction) as Sprite; return s && s.texture ? s : null; }

        // The sheets are square: a logo that is not is copied once, unscaled, onto the middle of a clear square of its longer side, or it would be stretched (A-55B, 2026-12-17).
        static RenderTexture Square(Sprite sprite, Rect r)
        {
            int w = Mathf.RoundToInt(r.width), h = Mathf.RoundToInt(r.height), side = Mathf.Max(w, h), id = sprite.GetInstanceID();
            if (w < 2 || h < 2 || Mathf.Abs(w - h) <= .02f * side || side > 4096 || (SystemInfo.copyTextureSupport & CopyTextureSupport.Basic) == 0) return null;
            if (Squares.TryGetValue(id, out var have) && have && have.IsCreated()) return have;
            var src = sprite.texture; var before = RenderTexture.active; var tmp = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            try
            {
                Graphics.Blit(src, tmp, new Vector2(r.width / src.width, r.height / src.height), new Vector2(r.x / src.width, r.y / src.height));
                var rt = new RenderTexture(side, side, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
                { name = "SB-3 logo square " + sprite.name, useMipMap = true, autoGenerateMips = false, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
                rt.Create(); RenderTexture.active = rt; GL.Clear(false, true, Color.clear);
                Graphics.CopyTexture(tmp, 0, 0, 0, 0, w, h, rt, 0, 0, (side - w) / 2, (side - h) / 2); rt.GenerateMips();
                if (have) Destroy(have);
                return Squares[id] = rt;
            }
            finally { RenderTexture.active = before; RenderTexture.ReleaseTemporary(tmp); }
        }
    }
}
