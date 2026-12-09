using System;
using System.Drawing;
using System.Windows.Forms;

namespace Qingxi
{
    sealed partial class GameForm
    {
        static readonly RectangleF HoldButton = new RectangleF(1149, 824, 117, 31);
        static readonly RectangleF WaveReportButton = new RectangleF(1274, 824, 123, 31);
        static readonly RectangleF ReportPrimary = new RectangleF(412, 626, 616, 48);
        static readonly RectangleF ReportOtherSaves = new RectangleF(412, 687, 616, 37);
        bool holdCursor, waveReportOpen;

        bool HasWaveReport { get { return battle != null && battle.WaveSevenReport != null && battle.WaveSevenReport.Completed; } }
        bool WaveSevenInView
        {
            get
            {
                return battle.Phase == Phase.Ready ? battle.Wave + 1 == Battle.ReportedWave :
                    battle.Phase == Phase.Raid && battle.Wave == Battle.ReportedWave;
            }
        }
        bool CanHoldSelection { get { return selected.Exists(u => u.Active && u.Damage > 0 && u.Passenger == null); } }

        void ChooseHold()
        {
            if (!CanHoldSelection) { battle.Alert("先选择要守位的战士，或按数字召回编队"); return; }
            holdCursor = true;
            attackCursor = false;
            placement = null;
            battle.Alert("左键点击战场或雷达设定守位 · 右键取消");
        }

        void PlaceHoldOrder(PointF position)
        {
            battle.HoldOrder(selected, position, activeSquad >= 0 ? squads[activeSquad] : null);
            holdCursor = false;
        }

        void DrawWaveSevenBrief(Graphics g)
        {
            Label(g, "第 7 波 · 两路来敌", 1151, 722, 16, Art.Paper, true);
            for (int route = 0; route < 2; route++)
            {
                int lane = Battle.WaveSpawnEntrance(Battle.ReportedWave, route == 0 ? 0 : 2);
                int total = 0, siege = 0;
                for (int i = 0; i < Battle.WaveEnemyCount(Battle.ReportedWave); i++)
                {
                    if (Battle.WaveSpawnEntrance(Battle.ReportedWave, i) != lane) continue;
                    total++;
                    if (Battle.WaveEnemyRole(Battle.ReportedWave, i) == Role.Siege) siege++;
                }
                float y = 758 + route * 32;
                Art.Oval(g, route == 0 ? Art.Amber : Art.Red, 1152, y + 6, 7, 7);
                Label(g, Battle.EntranceNames[lane], 1167, y, 14, Art.Paper);
                string detail = total + " 名" + (siege > 0 ? " · " + Battle.RoleName(Role.Siege) + " " + siege : "");
                Label(g, detail, 1396 - Measure(g, detail, 13), y + 1, 13, Art.Muted);
            }
        }

        void DrawWaveSevenRadar(Graphics g)
        {
            for (int route = 0; route < 2; route++)
            {
                int lane = Battle.WaveSpawnEntrance(Battle.ReportedWave, route == 0 ? 0 : 2);
                PointF entrance = OverviewPoint(Battle.Entrances[lane]);
                float x = Math.Max(Minimap.Left + 13, Math.Min(Minimap.Right - 13, entrance.X));
                float y = Math.Max(Minimap.Top + 13, Math.Min(Minimap.Bottom - 13, entrance.Y));
                Color color = route == 0 ? Art.Amber : Art.Red;
                Art.Line(g, color, 1.6f, entrance.X, entrance.Y, x, y);
                Art.Oval(g, Art.C(0x152521), x - 10, y - 10, 20, 20);
                Art.Ring(g, color, 2, x - 10, y - 10, 20, 20);
                CenterText(g, route == 0 ? "东" : "北", x, y - 8, 11, color, true);
            }
        }

        void DrawHoldMarkers(Graphics g, bool radar)
        {
            for (int i = 0; i < squads.Length; i++)
            {
                if (squads[i] == null) continue;
                int count = 0;
                PointF sum = PointF.Empty;
                foreach (Unit unit in squads[i])
                {
                    if (!unit.Active || unit.Job != Job.Hold) continue;
                    sum = Battle.Plus(sum, unit.TargetPoint.X, unit.TargetPoint.Y);
                    count++;
                }
                if (count == 0) continue;
                PointF world = new PointF(sum.X / count, sum.Y / count);
                PointF mark = radar ? OverviewPoint(world) : ScreenPoint(world);
                if (!(radar ? Minimap : Map).Contains(mark)) continue;
                Color color = Art.SquadColor(i);
                int radius = radar ? 7 : 11;
                Art.Oval(g, Art.A(215, Art.Panel), mark.X - radius, mark.Y - radius, radius * 2, radius * 2);
                Art.Ring(g, color, 1.3f, mark.X - radius, mark.Y - radius, radius * 2, radius * 2);
                CenterText(g, ((i + 1) % 10).ToString(), mark.X, mark.Y - (radar ? 6 : 9), radar ? 9 : 13, color, true);
            }
        }

        void OpenWaveReport()
        {
            if (!HasWaveReport) return;
            waveReportOpen = true;
            dragging = false;
            holdCursor = attackCursor = false;
            ClearPan();
            Invalidate();
        }

        int WaveSixCheckpoint()
        {
            return defeatCheckpoints.FindIndex(checkpoint => checkpoint.Info.Wave == Battle.ReportedWave - 1 && checkpoint.Info.Phase == Phase.Ready);
        }

        void DrawWaveReport(Graphics g)
        {
            WaveBattleReport report = battle.WaveSevenReport;
            Art.Rect(g, Art.A(194, Art.Ink), 0, 0, ViewWidth, ViewHeight);
            Art.Plaque(g, 372, 158, 696, 584, Art.Panel, Art.C(0x6f765e));
            Color outcome = report.Cleared ? Art.Jade : Art.Red;
            Label(g, "第 7 波战报", 412, 190, 36, Art.Paper, true, true);
            Label(g, report.Cleared ? "两路进攻已击退" : "议事堂失守", 412, 246, 18, outcome, true);
            ReportStat(g, 412, "击退敌军", report.Defeated.ToString());
            ReportStat(g, 570, "救治归队", report.Recovered.ToString());
            ReportStat(g, 728, "未能获救", report.Lost.ToString());
            ReportStat(g, 886, "作战用时", Timestamp((int)Math.Ceiling(report.Duration)));
            Label(g, "议事堂耐久", 412, 383, 19, Art.Paper, true);
            Label(g, report.StartingHallHp + " → " + report.EndingHallHp, 854, 384, 19, outcome, true);

            for (int route = 0; route < 2; route++)
            {
                int lane = Battle.WaveSpawnEntrance(Battle.ReportedWave, route == 0 ? 0 : 2);
                float y = 430 + route * 38;
                Art.Oval(g, route == 0 ? Art.Amber : Art.Red, 414, y + 7, 8, 8);
                Label(g, Battle.EntranceNames[lane], 433, y, 16, Art.Paper);
                Label(g, "对议事堂造成 " + report.HallDamage[lane + 1] + " 点伤害", 804, y, 16, Art.Muted);
            }
            if (report.HallDamage[0] > 0)
                Label(g, "另有 " + report.HallDamage[0] + " 点伤害未记录来袭路线", 412, 509, 14, Art.Muted);
            if (report.FatalRole.HasValue)
            {
                string lane = report.FatalOrigin > 0 && report.FatalOrigin <= Battle.EntranceNames.Length
                    ? Battle.EntranceNames[report.FatalOrigin - 1] + "的" : "";
                Label(g, "最后一击来自" + lane + Battle.RoleName(report.FatalRole.Value), 412, 550, 17, Art.Red, true);
            }
            if (report.Partial) Label(g, "这份战报从读取旧存档时开始记录。", 412, 582, 13, Art.Muted);
            if (report.Cleared) Button(g, ReportPrimary, "继续备战  ›", true);
            else
            {
                bool canRetry = WaveSixCheckpoint() >= 0;
                Button(g, ReportPrimary, canRetry ? "从第 6 波结算继续  ›" : "选择可用存档  ›", true);
                if (canRetry) Button(g, ReportOtherSaves, "查看其他恢复点", false);
            }
        }

        void ReportStat(Graphics g, int x, string title, string value)
        {
            Art.Plaque(g, x, 292, 142, 70, Art.PanelLight, Art.Edge);
            Label(g, title, x + 12, 303, 13, Art.Muted);
            Label(g, value, x + 12, 324, 23, Art.Paper, true);
        }

        void CloseWaveReport()
        {
            waveReportOpen = false;
            Invalidate();
        }

        void ConfirmWaveReport()
        {
            int retry = battle.WaveSevenReport.Cleared ? -1 : WaveSixCheckpoint();
            CloseWaveReport();
            if (retry < 0) return;
            defeatSelection = retry;
            ContinueFromCheckpoint();
            storyOpen = false;
        }

        void ClickWaveReport()
        {
            if (ReportPrimary.Contains(mouse)) ConfirmWaveReport();
            else if (!battle.WaveSevenReport.Cleared && ReportOtherSaves.Contains(mouse)) CloseWaveReport();
        }
    }
}
