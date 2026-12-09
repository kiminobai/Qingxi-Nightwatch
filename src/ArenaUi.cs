using System;
using System.Drawing;
using System.Windows.Forms;

namespace Qingxi
{
    sealed partial class GameForm
    {
        static readonly RectangleF ArenaBack = new RectangleF(338, 663, 142, 47);
        static readonly RectangleF ArenaStart = new RectangleF(874, 663, 226, 47);
        static readonly RectangleF ArenaPreviewBox = new RectangleF(785, 298, 312, 208);
        static readonly RectangleF ArenaTwoVsTwo = new RectangleF(789, 563, 153, 41);
        ArenaSettings arenaSettings;
        Bitmap arenaPreview;

        void OpenArenaSetup()
        {
            arenaSettings = new ArenaSettings();
            using (Bitmap field = Art.Terrain(Battlefield.Arenas[selectedStage]))
            {
                arenaPreview = new Bitmap(312, 208);
                using (Graphics g = Graphics.FromImage(arenaPreview)) g.DrawImage(field, 0, 0, 312, 208);
            }
        }

        void CloseArenaSetup()
        {
            arenaSettings = null;
            if (arenaPreview != null) arenaPreview.Dispose();
            arenaPreview = null;
        }

        static Color FactionColor(int faction) { return Art.C(ArenaSettings.Colors[faction]); }

        Color SideColor(int side)
        {
            if (battle.Arena == null) return side == 0 ? Art.Jade : Art.Red;
            return FactionColor(side == 0 ? battle.Arena.Settings.Player : side - 1);
        }

        static RectangleF ArenaFactionBox(int slot) { return new RectangleF(338, 294 + 77 * slot, 208, 65); }
        static RectangleF ArenaTeamBox(int slot) { return new RectangleF(556, 304 + 77 * slot, 99, 45); }
        static RectangleF ArenaDifficultyBox(int slot) { return new RectangleF(665, 304 + 77 * slot, 98, 45); }

        void DrawArenaSetup(Graphics g)
        {
            Battlefield field = Battlefield.Arenas[selectedStage];
            Art.Rect(g, Art.A(220, Art.Ink), 0, 0, ViewWidth, ViewHeight);
            Art.Plaque(g, 303, 169, 835, 568, Art.Panel, Art.C(0x737e67));
            Label(g, field.Name + " · 对抗设置", 338, 198, 32, Art.Paper, true, true);
            Label(g, "点击阵营选择自己。相同队号的阵营并肩作战。", 338, 248, 15, Art.Muted);
            CenterText(g, "队伍", 605, 277, 12, Art.Muted);
            CenterText(g, "AI 难度", 714, 277, 12, Art.Muted);
            for (int i = 0; i < ArenaSettings.Slots; i++)
            {
                RectangleF row = ArenaFactionBox(i);
                bool player = i == arenaSettings.Player;
                Color color = FactionColor(i);
                Art.Plaque(g, row.X, row.Y, row.Width, row.Height, player ? Art.C(0x36443c) : row.Contains(mouse) ? Art.PanelLight : Art.Ink,
                    player ? color : Art.Edge);
                Art.Icon(g, "flag", row.X + 13, row.Y + 15, 27, color);
                Label(g, ArenaSettings.Names[i], row.X + 50, row.Y + 8, 19, color, true);
                Label(g, ArenaSettings.Openings[i], row.X + 51, row.Y + 38, 12, Art.Muted);
                int team = arenaSettings.Team(i);
                bool active = player || arenaSettings.Opponents[i] != AiDifficulty.Off;
                Button(g, ArenaTeamBox(i), ArenaSettings.TeamNames[team] + "  ›",
                    team != 0 && team == arenaSettings.Team(arenaSettings.Player), active);
                string difficulty = ArenaSettings.Difficulties[(int)arenaSettings.Opponents[i]];
                Button(g, ArenaDifficultyBox(i), player ? "玩家" : difficulty + "  ›", player, !player);
            }

            g.DrawImage(arenaPreview, ArenaPreviewBox);
            Art.Border(g, Art.Edge, ArenaPreviewBox.X, ArenaPreviewBox.Y, ArenaPreviewBox.Width, ArenaPreviewBox.Height);
            for (int i = 0; i < ArenaSettings.Slots; i++)
            {
                PointF start = field.FactionStarts[i];
                float x = ArenaPreviewBox.X + ArenaPreviewBox.Width * start.X / field.Width;
                float y = ArenaPreviewBox.Y + ArenaPreviewBox.Height * start.Y / field.Height;
                bool active = i == arenaSettings.Player || arenaSettings.Opponents[i] != AiDifficulty.Off;
                Art.Oval(g, Art.Ink, x - 9, y - 9, 18, 18);
                Art.Oval(g, active ? FactionColor(i) : Art.Muted, x - 5, y - 5, 10, 10);
                if (i == arenaSettings.Player) Art.Ring(g, Art.Paper, 1.5f, x - 9, y - 9, 18, 18);
            }
            Label(g, field.Width + " × " + field.Height + "  ·  " + (arenaSettings.AiCount + 1) + " 个参战阵营", 789, 524, 15, Art.Paper, true);
            Button(g, ArenaTwoVsTwo, "快速 2v2", false);
            bool canStart = arenaSettings.HostileAiCount > 0;
            if (!canStart) Label(g, "至少需要一个敌对阵营才能开战。", 338, 615, 14, Art.Amber);
            Button(g, ArenaBack, "返回选图", false);
            Button(g, ArenaStart, "开始对抗  ›", true, canStart);
        }

        void ChooseArenaFaction(int slot)
        {
            AiDifficulty previous = arenaSettings.Opponents[slot];
            arenaSettings.Opponents[arenaSettings.Player] = previous;
            arenaSettings.Opponents[slot] = AiDifficulty.Off;
            arenaSettings.Player = slot;
        }

        void StartArena()
        {
            if (arenaSettings.HostileAiCount > 0) StartStage(selectedStage, arenaSettings);
        }

        void ClickArenaSetup()
        {
            if (ArenaBack.Contains(mouse)) { CloseArenaSetup(); return; }
            if (ArenaTwoVsTwo.Contains(mouse)) { arenaSettings.SetUpTwoVsTwo(); return; }
            if (ArenaStart.Contains(mouse)) { StartArena(); return; }
            for (int i = 0; i < ArenaSettings.Slots; i++)
            {
                if (ArenaFactionBox(i).Contains(mouse)) { ChooseArenaFaction(i); return; }
                if (ArenaTeamBox(i).Contains(mouse) && (i == arenaSettings.Player || arenaSettings.Opponents[i] != AiDifficulty.Off))
                {
                    arenaSettings.Teams[i] = (arenaSettings.Team(i) + 1) % ArenaSettings.TeamNames.Length;
                    return;
                }
                if (i == arenaSettings.Player || !ArenaDifficultyBox(i).Contains(mouse)) continue;
                arenaSettings.Opponents[i] = (AiDifficulty)(((int)arenaSettings.Opponents[i] + 1) % ArenaSettings.Difficulties.Length);
                return;
            }
        }

        void PressArenaKey(Keys key)
        {
            if (key == Keys.Escape) CloseArenaSetup();
            else if (key == Keys.Enter) StartArena();
            else if (key >= Keys.D0 + 1 && key <= Keys.D0 + ArenaSettings.Slots) ChooseArenaFaction(key - Keys.D0 - 1);
        }

        string ArenaBriefKey()
        {
            string key = ":" + battle.PlayerEliminated;
            foreach (RivalBase rival in battle.Arena.Rivals)
                if (rival != null)
                    key += ":" + rival.Headquarters.Hp + "/" + rival.Defending + "/" + rival.Barracks.Alive;
            return key;
        }

        void DrawArenaBrief(Graphics g)
        {
            ArenaMatch arena = battle.Arena;
            int playerTeam = arena.Settings.Team(arena.Settings.Player);
            bool allied = arena.Settings.AiCount > arena.Settings.HostileAiCount;
            Label(g, allied ? "队伍对抗" : "多阵营对抗", 1150, 572, 17, Art.Paper, true, true);
            string team = playerTeam == 0 ? "" : " · " + ArenaSettings.TeamNames[playerTeam];
            Label(g, ArenaSettings.Names[arena.Settings.Player] + team, 1150, 604, 15, FactionColor(arena.Settings.Player), true);
            Label(g, battle.PlayerEliminated ? "我方出局 · 观战盟友" : "摧毁所有敌方指挥所", 1150, 632, 13, Art.Muted);
            if (battle.Phase == Phase.Ready)
                Button(g, Early, "提前开战  ·  " + Timestamp((int)Math.Ceiling(Math.Max(0, battle.Countdown))), false);
            else Label(g, allied ? "友军与敌军指挥所" : "敌方指挥所", 1150, 672, 13, Art.Paper, true);

            int row = 0;
            for (int i = 0; i < arena.Rivals.Length; i++)
            {
                RivalBase rival = arena.Rivals[i];
                if (rival == null) continue;
                float y = 711 + row++ * 34;
                Color color = rival.Headquarters.Alive ? FactionColor(i) : Art.Muted;
                Art.Oval(g, color, 1150, y + 5, 8, 8);
                Label(g, ArenaSettings.Names[i], 1165, y, 13, color, true);
                string detail = !rival.Headquarters.Alive ? "出局" : !rival.Barracks.Alive ? "停产" :
                    rival.Defending ? "回防" : ArenaSettings.Difficulties[(int)arena.Settings.Opponents[i]];
                if (!battle.AreHostile(0, rival.Headquarters.Side)) detail = "盟友 · " + detail;
                Label(g, detail, 1396 - Measure(g, detail, 12), y, 12, Art.Muted);
                DrawBar(g, 1165, y + 19, 230, 3, rival.Headquarters.Hp / (float)rival.Headquarters.MaxHp, color);
            }
        }
    }
}
