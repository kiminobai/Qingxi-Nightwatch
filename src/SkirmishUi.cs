using System;
using System.Drawing;

namespace Qingxi
{
    sealed partial class GameForm
    {
        string SkirmishBriefKey()
        {
            RivalBase rival = battle.Rival;
            return rival.Headquarters.Hp + ":" + rival.Warehouse.Alive + ":" + rival.Barracks.Alive + ":" + rival.Defending + ":" +
                rival.Raids + ":" + (int)Math.Ceiling(rival.NextRaid - battle.Elapsed);
        }

        void DrawSkirmishBrief(Graphics g)
        {
            RivalBase rival = battle.Rival;
            Battlefield field = battle.Field;
            Label(g, "攻防对抗 · " + battle.Field.Name, 1150, 569, 16, Art.Paper, true, true);
            Art.Rect(g, Art.C(0x12221e), 1149, 598, 248, 55);
            Art.Border(g, Art.Edge, 1149, 598, 248, 55);
            Art.Icon(g, "swords", 1160, 609, 24, Art.Red);
            Label(g, "敌军指挥所", 1194, 604, 15, Art.Paper, true);
            string health = rival.Headquarters.Hp + " / " + rival.Headquarters.MaxHp;
            Label(g, health, 1386 - Measure(g, health, 11), 609, 11, Art.Muted);
            DrawBar(g, 1195, 633, 190, 5, rival.Headquarters.Hp / (float)rival.Headquarters.MaxHp, Art.Red);
            if (battle.Phase == Phase.Ready)
                Button(g, Early, "提前开战  ·  " + Timestamp((int)Math.Ceiling(Math.Max(0, battle.Countdown))), false);
            else
            {
                string pressure = rival.Defending ? "敌军正在回防" : !rival.Barracks.Alive ? "敌军增援已中断" :
                    field.PassName(rival.Raids % field.PassCount) + "反攻集结  ·  " + Timestamp((int)Math.Max(0, Math.Ceiling(rival.NextRaid - battle.Elapsed)));
                CenterText(g, pressure, 1273, 671, 14, Art.Red, true);
            }
            Art.Line(g, Art.Edge, 1, 1150, 709, 1397, 709);
            int warehouseLane = field.Skirmish.WarehouseLane;
            Objective(g, 721, field.PassName(warehouseLane) + "仓库", !rival.Warehouse.Alive, rival.Warehouse.Alive ? "提供补给" : "已摧毁");
            Objective(g, 756, field.PassName(1 - warehouseLane) + "兵营", !rival.Barracks.Alive, rival.Barracks.Alive ? "训练敌军" : "已摧毁");
            Objective(g, 791, "攻破指挥所", !rival.Headquarters.Alive, rival.Headquarters.Alive ? "主目标" : "已攻破");
        }

        void DrawRivalMarker(Graphics g)
        {
            Building headquarters = battle.Rival.Headquarters;
            if (!headquarters.Alive) return;
            PointF p = ScreenPoint(headquarters.Pos);
            if (Map.Contains(p)) return;
            float x = Math.Max(Map.Left + 74, Math.Min(Map.Right - 74, p.X));
            float y = Math.Max(Map.Top + 14, Math.Min(Map.Bottom - 30, p.Y));
            string arrow = p.X > Map.Right ? " →" : p.X < Map.Left ? " ←" : p.Y > Map.Bottom ? " ↓" : " ↑";
            DrawMapTag(g, x, y, "敌军指挥所" + arrow, Art.Red, "flag", true);
        }
    }
}
