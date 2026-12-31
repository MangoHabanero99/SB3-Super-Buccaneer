// The readouts on the windscreen arch and the bay screen (pilot, 2026-12-21: "change the look of the text on the panels on the
// cockpit frame to match what we did for the A-55B for weapon selection, flares/jammer, laser"; "change the bay stores to say BAY
// CAMERA STBDY and only turn on when bomb bay is used"). Pages over the glass (SuperBuccaneerScreenPage.cs) in the A-55B strip's
// look: dim green titles over large bright values, a thin rule between two fields, amber when something has run out.
//   0 FLARES   the flares left, or POWER and the battery's charge while the jammer is the selected countermeasure
//   1 WEAPON   the selected weapon's picture (the aircraft menu's) and name | AMMO
//   2 LASER    targets lased / most at once; NONE, STBY or LASING
//   3 bay      BAY CAMERA / STBY; hides while the bay camera's picture is on (Systems: from the doors' first movement until 2 s after
//              they close). OFF with the bay gun fitted, which holds the bay open
// Values: Systems.UpdateOverhead, 20 times a second. The old LED cells under the pages are not drawn. Serialized: Unity objects only.
using System;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace SuperBuccaneerS1A
{
    public sealed class Readouts : MonoBehaviour
    {
        public Transform[] anchors = new Transform[0];  // flares, weapon, laser, bay: each display's middle; y stretched so the page looks upright from the eye
        public Vector2[] sizes = new Vector2[0];        // each page as seen from the eye (m)
        public float[] leans = new float[0];            // each page's lean (ScreenPage.Lean)
        public Renderer[] replaced = new Renderer[0];   // the LED cells and labels under the pages
        public Material lineMaterial, textMaterial;
        public Systems systems;

        static readonly Color Title = new Color(.3f, .62f, .38f), On = new Color(.42f, 1f, .54f), Rule = new Color(.14f, .28f, .17f), Amber = ScreenPage.Amber;
        ScreenPage[] pages; BootTerminal bayBoot; ScreenPage.Line cmTitle, cm, weapon, ammo, laser, laserState, bayState; ScreenPage.Paint picture;
        bool built, failed; float next; UnityEngine.Object shownInfo; FieldInfo fIcon;

        void OnDestroy() { if (pages != null) foreach (var p in pages) p?.Destroy(); }

        void LateUpdate()
        {
            if (failed || !systems || anchors.Length != 4 || leans.Length != 4) return;
            bool on = systems.CockpitViewed;
            if (!built)
            {
                if (!on) return;
                try { Build(); } catch (Exception e) { failed = true; Hide(false); if (pages != null) foreach (var p in pages) p?.root.gameObject.SetActive(false); Debug.LogWarning("[Buccaneer] readouts not built: " + e.Message); return; }
            }
            for (int i = 0; i < 4; i++) if (!pages[i].root) { failed = true; return; }      // the display went with its wreckage (2026-12-30: 240 errors after a break-up)
            for (int i = 0; i < 4; i++) { bool show = on && (i != 3 || !systems.BayCameraOn); if (pages[i].root.gameObject.activeSelf != show) pages[i].root.gameObject.SetActive(show); }
            if (!on) return;
            bayBoot.Step(systems.BootSeconds);
            bool ready = systems.StripReady, test = systems.StripTest;
            for (int i = 0; i < 3; i++) if (pages[i].content.gameObject.activeSelf != (ready || test)) pages[i].content.gameObject.SetActive(ready || test);
            if (Time.time < next) return; next = Time.time + Systems.StoresReadoutSeconds;
            if (test) Test(); else if (ready) Draw();
        }
        void Hide(bool hide) { systems.CellsCovered = hide; foreach (var r in replaced) if (r) r.forceRenderingOff = hide; }      // not `enabled`: the game switches that on entering the cockpit

        void Build()
        {
            pages = new ScreenPage[4]; string[] names = { "flares", "weapon", "laser", "bay" };
            for (int i = 0; i < 4; i++)
            {
                var p = pages[i] = new ScreenPage("SB-3 readout " + names[i], anchors[i], .001f, sizes[i].x * 1000f, sizes[i].y * 1000f, textMaterial, lineMaterial) { Lean = leans[i] };
                p.Quads(p.root, "backing", new System.Collections.Generic.List<Vector4> { new Vector4(0, 0, p.W, p.H) }, 0f, Color.black);
            }
            ScreenPage.Line Put(ScreenPage p, string name, float x0, float x1, float y, float h, int align, Color colour, string text, float z = -.25f)      // shares of the page
                => p.Text(p.content, name, p.W * x0, p.H * y, p.W * (x1 - x0), p.H * h, align, colour, text, p.H * h / 1.37f, z);
            const float TitleY = .06f, TitleH = .28f, ValueY = .31f, ValueH = .66f;
            cmTitle = Put(pages[0], "title", .05f, .95f, TitleY, TitleH, 1, Title, "FLARES"); cm = Put(pages[0], "value", .05f, .95f, ValueY, ValueH, 1, On, "--");
            const float Split = .77f; var w = pages[1];
            Put(w, "weapon title", .04f, Split - .02f, TitleY, TitleH, 1, Title, "WEAPON"); Put(w, "ammo title", Split + .02f, .97f, TitleY, TitleH, 1, Title, "AMMO");
            picture = w.Picture(w.content, "weapon picture", new Vector4(w.W * .03f, w.H * .38f, w.W * .235f, w.H * .92f), -.25f, On);
            weapon = Put(w, "weapon", .245f, Split - .02f, .34f, .60f, 1, On, "--"); ammo = Put(w, "ammo", Split + .02f, .97f, ValueY, ValueH, 1, On, "--");
            w.Quads(w.content, "rule", new System.Collections.Generic.List<Vector4> { new Vector4(w.W * Split - .2f, w.H * .12f, w.W * Split + .2f, w.H * .88f) }, -.2f, Rule);
            Put(pages[2], "title", .06f, .50f, TitleY, TitleH, 0, Title, "LASER"); laserState = Put(pages[2], "state", .50f, .94f, TitleY, TitleH, 2, Title, "--"); laser = Put(pages[2], "value", .05f, .95f, ValueY, ValueH, 1, On, "--");
            Put(pages[3], "title", .05f, .95f, .17f, .27f, 1, Title, "BAY CAMERA"); bayState = Put(pages[3], "state", .05f, .95f, .47f, .40f, 1, On, "STBY");
            bayBoot = new BootTerminal(pages[3], Array.Empty<string>(), 1f, 7); Hide(true); built = true;
        }

        static string Int(int n) => n.ToString(CultureInfo.InvariantCulture);
        void Test()      // the strip's lamp test
        {
            pages[0].Write(cm, "888", On); pages[1].Write(weapon, "8888888", On); pages[1].Write(ammo, "888", On); pages[2].Write(laser, "8/8", On); pages[2].Write(laserState, "888888", On);
            cmKey = ammoKey = laserKey = int.MinValue; weaponKey = null;      // Draw writes only what changed: all of it is new after the test
        }
        int cmKey = int.MinValue, ammoKey = int.MinValue, laserKey = int.MinValue, bayKey = -1; string weaponKey;
        void Draw()
        {
            var y = systems; bool jam = y.JammerSelected; int left = jam ? Mathf.RoundToInt(y.PowerShown * 100f) : y.FlaresNow, key = left * 2 + (jam ? 1 : 0);
            if (key != cmKey) { cmKey = key; pages[0].Write(cmTitle, jam ? "POWER" : "FLARES"); pages[0].Write(cm, jam ? Int(left) + "%" : Int(left), left == 0 ? Amber : On); }
            string name = y.WeaponQtyNow == int.MinValue || string.IsNullOrEmpty(y.WeaponNow) ? "--" : y.WeaponNow;
            if (name != weaponKey) { weaponKey = name; pages[1].Write(weapon, name.ToUpperInvariant(), On); }
            if (y.WeaponQtyNow != ammoKey) { ammoKey = y.WeaponQtyNow; pages[1].Write(ammo, ammoKey == int.MinValue ? "--" : Int(ammoKey), ammoKey == 0 ? Amber : On); }
            var info = y.WeaponInfoNow;
            if (!ReferenceEquals(info, shownInfo))
            {
                shownInfo = info; Sprite icon = null;
                if (info) { if (fIcon == null || !fIcon.DeclaringType.IsInstanceOfType(info)) fIcon = info.GetType().GetField("weaponIcon", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic); icon = fIcon?.GetValue(info) as Sprite; }
                pages[1].Show(picture, icon);
            }
            int lased = y.LaserOnNow, most = y.LaserMaxNow; key = lased * 100 + most;
            if (key != laserKey) { laserKey = key; pages[2].Write(laser, most > 0 ? Int(lased) + "/" + Int(most) : "--", lased > 0 ? On : Title); pages[2].Write(laserState, most <= 0 ? "NONE" : lased > 0 ? "LASING" : "STBY", lased > 0 ? On : Title); }
            int bay = y.BayCameraAllowed ? 0 : 1; if (bay != bayKey) { bayKey = bay; pages[3].Write(bayState, bay == 0 ? "STBY" : "OFF", bay == 0 ? On : Title); }
        }
    }
}