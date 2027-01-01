#if CLIENT
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;

namespace CrewWorkPriorities
{
    /// <summary>Local read-only preview for purchase and fabrication. No simulated items or input controls.</summary>
    internal static partial class GearCompare
    {
        /// <summary>One comparison on the current computer. Drop all object references on exit.</summary>
        private static Preview active;

        /// <summary>Current hover, local player and the measured presentation for this resolution.</summary>
        private sealed class Preview
        {
            public Character Player;
            public GUIComponent Hover;
            public Item Selected;
            public double CheckAt;
            public ItemPrefab Offer;
            public int? Quality;
            public Item Worn;
            public int? WornQuality;
            public string Language;
            public bool Craft;
            public int Width, Height;
            public float Scale;
            public Card Panel;
        }

        internal static Module Register() => new Module("裝備比較")
        {
            Release = () => active = null,
            Patches = p => p.Patch(typeof(GUI), nameof(GUI.Draw), typeof(GearCompare),
                postfix: nameof(DrawPostfix), args: new[] { typeof(Camera), typeof(SpriteBatch) })
        };

        /// <summary>GameScreen draws the GUI before ending the sprite batch. Read, never edit, the vanilla tooltip.</summary>
        public static void DrawPostfix(SpriteBatch spriteBatch)
        {
            try
            {
                if (!Config.Enabled || !Fixes.GearCompare.On || GUI.DisableHUD || GUI.PauseMenuOpen ||
                    GUI.MouseOn == null || GameMain.GameSession?.IsRunning != true ||
                    Character.Controlled is not Character player || player.Removed || player.IsDead || player.Inventory == null)
                {
                    active = null;
                    return;
                }
                var hover = GUI.MouseOn;
                double now = GameClock.Real;
                if (active == null || active.Player != player)
                {
                    active = new Preview { Player = player };
                }
                var view = active;
                int width = GameMain.GraphicsWidth, height = GameMain.GraphicsHeight;
                if (hover != view.Hover || view.Selected != player.SelectedItem || now >= view.CheckAt ||
                    width != view.Width || height != view.Height || GUI.Scale != view.Scale)
                {
                    view.CheckAt = now + 0.25;
                    view.Hover = hover;
                    view.Selected = player.SelectedItem;
                    if (!Candidate(hover, player, out var item, out var quality, out bool craft))
                    {
                        view.Panel = null;
                        view.Offer = null;
                        view.Worn = null;
                        view.Width = width;
                        view.Height = height;
                        view.Scale = GUI.Scale;
                        return;
                    }
                    Item worn = Equipped(item, player);
                    int? wornQuality = worn?.Quality;
                    if (item != view.Offer || worn != view.Worn || craft != view.Craft || quality != view.Quality ||
                        wornQuality != view.WornQuality || view.Language != Languages.Here ||
                        width != view.Width || height != view.Height || GUI.Scale != view.Scale)
                    {
                        view.Offer = item;
                        view.Quality = quality;
                        view.Craft = craft;
                        view.Worn = worn;
                        view.WornQuality = wornQuality;
                        view.Language = Languages.Here;
                        view.Width = width;
                        view.Height = height;
                        view.Scale = GUI.Scale;
                        view.Panel = BuildCard(view);
                    }
                }
                view.Panel?.Draw(spriteBatch, width, height);
            }
            catch (Exception e)
            {
                if (active != null) { active.Panel = null; }
                SettingsMenu.Fail("GearCompare", e);
            }
        }

        private static string Label(string key) => SettingsWindow.Text("cwpmenu.compare." + key, key);

        /// <summary>Build only when the equipment, quality, language or display actually changes.</summary>
        private static Card BuildCard(Preview view)
        {
            var offer = new List<Stat>();
            var current = new List<Stat>();
            Describe(view.Offer, view.Quality, offer);
            if (view.Worn != null) { Describe(view.Worn.Prefab, view.WornQuality, current); }
            string area = Region(view.Offer);
            string wornArea = view.Worn == null ? null : Region(view.Worn.Prefab);
            var rows = Pair(offer, current, view.Worn != null && SameProtection(view.Offer, view.Worn.Prefab));
            if (view.Quality == null && view.Offer.ConfigElement?.GetChildElement("Quality") != null)
            {
                int i = rows.FindIndex(r => r.Key == "quality");
                var quality = new Row("quality", "?", i >= 0 ? rows[i].Worn : Missing, Missing, 0);
                if (i >= 0) { rows.RemoveAt(i); }
                rows.Insert(0, quality);
            }
            if (rows.Count == 0) { return null; }
            string Name(ItemPrefab item, string region) => (item.Name.Value ?? item.Identifier.Value).Replace('\n', ' ').Replace('\r', ' ') +
                (region == null ? "" : " · " + Label(region));
            string title = Name(view.Offer, area);
            string reference = view.Worn != null ? Name(view.Worn.Prefab, wornArea) : Label("none");
            return new Card(view, title, reference, rows);
        }
    }
}
#endif
