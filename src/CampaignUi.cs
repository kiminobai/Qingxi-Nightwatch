using System;
using System.Drawing;

namespace Qingxi
{
    sealed partial class GameForm
    {
        static readonly string[] ChapterTitles = { "残钟鸣响", "河谷工坊", "城下铁潮", "点亮时塔" };
        static readonly string[][] ChapterLines = {
            new[] { "斥候倒在东路，带回消息的只有他的同袍。关外的流军正沿河谷向青溪村逼近。", "老匠人在议事堂的石碑里发现一张工坊图纸，声称它能唤醒沉睡多年的时塔。", "救回斥候，采集资源。先把兵营排进建筑队列，完工后再把它部署在空地。" },
            new[] { "首轮守城过后，斥候从敌人的辎重车上找到时塔残片。铁匠把它装进新炉。", "森林可以补种，石矿却会见底。农田和林场能持续生产，采石场要靠近仍有储量的石矿。", "筹集材料，在科技栏推进到工坊时代。敌军的弓手和重甲兵会越来越多。" },
            new[] { "议事堂的炉火烧过整夜。匠人破解了残片上的齿轮图，只等工坊把它变成能用的军械。", "关外构筑了破城机，下一轮不再只靠步兵。军械散落在战场上，老兵会捡来装备。", "合适的兵种会自动拾取附近更好的装备。用工业科技加固防线。" },
            new[] { "最后一块残片嵌入时塔。塔顶亮起青光，对岸却同时吹响两处号角。", "未来时代的脉冲塔可以覆盖更远的道路。无论有没有最后的蓝图，都要守住议事堂。", "出发前检查集结点、医护兵和两条进攻路线。守住最后两波，青溪村就能等到天亮。" }
        };
        static readonly string[][] OutpostTitles = {
            new[] { "两桥烽火", "对岸的粮道" },
            new[] { "群山回响", "断脊之夜" }
        };
        static readonly string[][][] OutpostLines = {
            new[] {
                new[] { "青溪村熬到了天亮。巡哨发现流军正在双桥渡口集结，准备沿补给线再打回来。", "河水把战场分成两岸。敌军只能从北桥或南桥渡河，雷达标出了两座桥。", "在两处桥头设守位。河东的石矿和粮地储量充足，夺下桥头后可就近建仓库。" },
                new[] { "南桥的斥候发现两个方向的火把同时亮起。敌军准备分兵渡河。", "把预备队放在两桥之间，可以沿西岸支援吃紧的桥头。", "桥头要留出通往医庐的退路，撤下来的伤兵还能加入下一场防守。" }
            },
            new[] {
                new[] { "流军退入断脊山口，试图抢在青溪村守军到达前封锁最后一条商道。", "整条岩脊只有南北两个山口可通行。重甲兵与破城机会从不同谷道逼近。", "用栅栏和箭塔控制山口，弩手优先拦破城机。分一队保护运送石料的村民。" },
                new[] { "先头部队被击退后，岩壁另一侧响起两处号角。敌军要在天亮前作最后一次合击。", "守住两条谷道的交叉口，保留一队机动兵。岩脊后方的敌军需要绕过山口。", "补齐守军，守到最后一波结束。渡口和青溪村就能重新通商。" }
            }
        };
        static string[] SkirmishBriefing(Battlefield field)
        {
            int warehouseLane = field.Skirmish.WarehouseLane;
            return new[] {
                "敌军兵营会持续补兵，并分批沿" + field.PassName(0) + "和" + field.PassName(1) + "发起反攻。",
                "走" + field.PassName(warehouseLane) + "攻破敌军仓库可削弱补给。走" + field.PassName(1 - warehouseLane) + "拆掉兵营可切断增援。",
                "选中部队，右键敌军建筑发起进攻。攻破敌军指挥所获胜，己方议事堂失守则战败。"
            };
        }
        static readonly RectangleF StoryContinue = new RectangleF(472, 616, 496, 47);
        static readonly RectangleF EraBox = new RectangleF(1150, 325, 246, 61);
        ConstructionOrder placement;
        BuildingType? plan { get { return placement == null ? (BuildingType?)null : placement.Type; } }
        bool storyOpen;
        int seenChapter;

        void ResetStory()
        {
            storyOpen = true;
            seenChapter = 0;
        }

        void RevealChapter()
        {
            if (Finished || battle.Chapter <= seenChapter) return;
            seenChapter = battle.Chapter;
            storyOpen = true;
            dragging = false;
            ClearPan();
        }

        void DrawStory(Graphics g)
        {
            Art.Rect(g, Art.A(208, Art.Ink), 0, 0, ViewWidth, ViewHeight);
            Art.Plaque(g, 411, 202, 618, 498, Art.Panel, Art.C(0x6f765e));
            int chapter = battle.Chapter;
            int stage = battle.StageIndex;
            string title = battle.IsSkirmish ? battle.Field.Name : stage == 0 ? ChapterTitles[chapter] : OutpostTitles[stage - 1][chapter];
            string[] lines = battle.Arena != null ? new[] {
                "你率领" + battle.ArenaFactionName(0) + "进入战场。各阵营分别训练部队，同队阵营并肩作战。",
                "滚轮缩放战场，雷达上的彩色圆环标出各方指挥所。夺取通道可以保护补给线。",
                "攻破所有敌方指挥所即可获胜。你所在队伍的指挥所全部失守后战败。"
            } : battle.IsSkirmish ? SkirmishBriefing(battle.Field) : stage == 0 ? ChapterLines[chapter] : OutpostLines[stage - 1][chapter];
            Art.Icon(g, "flag", 465, 250, 32, Art.Amber);
            Label(g, battle.IsSkirmish ? "攻防对抗" : "第 " + (stage + 1) + " 关 · " + battle.Field.Name, 513, 252, 15, Art.Amber, true);
            Label(g, title, 465, 302, 39, Art.Paper, true, true);
            Art.Line(g, Art.Edge, 1, 466, 369, 974, 369);
            for (int i = 0; i < lines.Length; i++)
                using (var brush = new SolidBrush(i == 2 ? Art.Amber : Art.Paper))
                    g.DrawString(lines[i], FontFor(16, false, false), brush, new RectangleF(467, 392 + i * 69, 501, 57));
            Button(g, StoryContinue, chapter == 0 ? "进入战场" : "返回战场", true);
        }

        static RectangleF ConstructionBox(int i)
        {
            return new RectangleF(1150 + i * 50, 513, 46, 26);
        }

        string ConstructionKey(bool progress)
        {
            string key = ":build:" + battle.Age;
            for (int i = 0; i < battle.Construction.Count; i++)
            {
                ConstructionOrder order = battle.Construction[i];
                key += ":" + (int)order.Type + (order.Ready ? "r" : "p");
                if (progress) key += Math.Floor(order.Progress * 50).ToString() + (ConstructionBox(i).Contains(mouse) ? "h" : "");
            }
            return key;
        }

        void DrawConstructionCards(Graphics g)
        {
            for (int i = 0; i < Plans.Length; i++)
            {
                BuildingType type = Plans[i];
                RectangleF box = PlanBox(i);
                int[] cost = Battle.Cost(type);
                bool ready = battle.Construction.Exists(order => order.Type == type && order.Ready);
                bool active = plan == type;
                bool allowed = ready || (battle.BuildingUnlocked(type) && battle.CanPay(cost) && battle.Construction.Count < Battle.ConstructionLimit);
                Color fill = active ? Art.C(0x3e3d2c) : box.Contains(mouse) ? Art.PanelLight : Art.C(0x21352f);
                Art.Plaque(g, box.X, box.Y, box.Width, box.Height, fill, active || ready ? Art.Amber : Art.Edge);
                Art.Icon(g, BuildingIcon(type), box.X + 7, box.Y + 7, 20, ready ? Art.Amber : allowed ? Art.Jade : Art.Muted);
                Label(g, Battle.BuildingName(type), box.X + 32, box.Y + 2, 12, allowed ? Art.Paper : Art.Muted, true);
                Label(g, "Alt+" + (i + 1) % 10, box.Right - 28, box.Y + 3, 8, Art.Muted);
                if (ready) Label(g, "待放置", box.X + 32, box.Y + 17, 11, Art.Amber, true);
                else if (!battle.BuildingUnlocked(type)) Label(g, "未来时代解锁", box.X + 32, box.Y + 17, 10, Art.Muted);
                else DrawCosts(g, cost, box.X + 30, box.Y + 17, 28);
            }
        }

        void DrawConstructionQueue(Graphics g)
        {
            int count = battle.Construction.Count;
            string label = count == 0 ? "建筑队列 · 完工后放置" : "建筑队列 · 右键取消";
            Label(g, label, 1150, 495, 11, Art.Paper, true);
            Label(g, count + " / " + Battle.ConstructionLimit, 1367, 495, 11, Art.Muted);
            for (int i = 0; i < Battle.ConstructionLimit; i++)
            {
                RectangleF slot = ConstructionBox(i);
                ConstructionOrder order = i < count ? battle.Construction[i] : null;
                bool ready = order != null && order.Ready;
                bool active = order != null && order.Progress > 0;
                Art.Plaque(g, slot.X, slot.Y, slot.Width, slot.Height, slot.Contains(mouse) ? Art.PanelLight : Art.Ink, ready || active ? Art.Amber : Art.Edge);
                if (order == null) continue;
                Art.Icon(g, BuildingIcon(order.Type), slot.X + 7, slot.Y + 4, 15, ready ? Art.Amber : Art.Jade);
                Label(g, ready ? "✓" : (int)(order.Progress * 100) + "%", slot.X + 24, slot.Y + 6, 9, ready ? Art.Amber : Art.Muted);
                if (active) DrawBar(g, slot.X + 3, slot.Bottom - 3, slot.Width - 6, 2, order.Progress, Art.Amber);
            }
            ConstructionOrder building = battle.Construction.Find(order => !order.Ready);
            if (building != null) DrawBar(g, 1150, 543, 246, 4, building.Progress, Art.Amber);
        }

        bool ClickConstructionQueue(bool cancel)
        {
            for (int i = 0; i < battle.Construction.Count; i++)
            {
                if (!ConstructionBox(i).Contains(mouse)) continue;
                ConstructionOrder order = battle.Construction[i];
                if (cancel)
                {
                    if (battle.CancelConstruction(i) && placement == order) placement = null;
                }
                else if (order.Ready) SelectPrepared(order);
                else battle.Alert(Battle.BuildingName(order.Type) + "尚未完工");
                return true;
            }
            if (!cancel) return false;
            for (int i = 0; i < Plans.Length; i++)
            {
                if (!PlanBox(i).Contains(mouse)) continue;
                int found = battle.Construction.FindLastIndex(order => order.Type == Plans[i]);
                if (found < 0) return false;
                if (battle.Construction[found] == placement) placement = null;
                return battle.CancelConstruction(found);
            }
            return false;
        }

        void SelectPrepared(ConstructionOrder order)
        {
            ChangeTab(CommandTab.Build);
            placement = order;
            battle.Alert("选择空地放置" + Battle.BuildingName(order.Type) + " · 右键退出放置");
        }

        void DrawEraPanel(Graphics g)
        {
            Tech? next = battle.NextEraTech;
            RectangleF box = EraBox;
            Art.Plaque(g, box.X, box.Y, box.Width, box.Height, box.Contains(mouse) ? Art.PanelLight : Art.C(0x303a2d), Art.Amber);
            Art.Icon(g, "hall", box.X + 11, box.Y + 12, 24, Art.Amber);
            Label(g, next.HasValue ? "进阶 · " + Battle.TechName(next.Value) : "未来时代 · 已达到", box.X + 45, box.Y + 6, 14, Art.Amber, true);
            Label(g, "当前 " + Battle.EraName(battle.Age), box.X + 45, box.Y + 27, 11, Art.Paper);
            if (next.HasValue)
            {
                if (battle.Researching == next) DrawBar(g, box.X + 46, box.Bottom - 10, box.Width - 59, 4, battle.ResearchProgress, Art.Amber);
                else DrawCosts(g, Battle.Cost(next.Value), box.X + 46, box.Y + 44, 42);
            }
            else Label(g, "已解锁脉冲塔和能量武器", box.X + 45, box.Y + 44, 11, Art.Jade);
        }

    }
}
