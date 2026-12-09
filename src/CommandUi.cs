using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Qingxi
{
    sealed partial class GameForm
    {
        static readonly Keys[] RoleKeys = { Keys.Z, Keys.X, Keys.C, Keys.B, Keys.N, Keys.J, Keys.D };
        static readonly string[] ShortRoles = { "村民", "刀盾", "弓手", "医护", "长矛", "弩手", "修理" };
        static readonly string[] ModeHelp = { "停用所选村民的自动分工。", "自动伐木或经营林场。可补种缺货的林地。", "自动采石。矿点耗尽后转去其他矿点。", "自动种田或收粮。可补种采空的谷地。", "按库存与现有分工自动补缺。交货后定期重新评估。" };
        readonly int[] squadAssignedAt = new int[10];
        int squadAssignment;
        List<Unit> otherHalf;

        static RectangleF RoleFilterBox(int i) { return new RectangleF(39 + i * 47, 807, 44, 44); }
        static RectangleF WorkerModeBox(int i) { return new RectangleF(776 + i * 64, 793, 58, 34); }

        int SquadOf(Unit unit)
        {
            if (activeSquad >= 0 && squads[activeSquad] != null && squads[activeSquad].Contains(unit)) return activeSquad;
            int mostRecent = -1;
            for (int i = 0; i < squads.Length; i++)
                if (squads[i] != null && (mostRecent < 0 || squadAssignedAt[i] > squadAssignedAt[mostRecent]) && squads[i].Contains(unit)) mostRecent = i;
            return mostRecent;
        }

        int SelectedWorkers(out int mask)
        {
            mask = 0;
            int count = 0;
            foreach (Unit unit in selected)
            {
                if (unit.Role != Role.Worker || !unit.Active) continue;
                count++;
                mask |= 1 << (int)unit.Automation;
            }
            return count;
        }

        string ControlPanelKey()
        {
            int mask;
            int workers = SelectedWorkers(out mask);
            int hovered = -1;
            if (selected.Count > 1)
                for (int i = 0; i < RoleKeys.Length; i++) if (RoleFilterBox(i).Contains(mouse)) hovered = i;
            if (workers > 0)
                for (int i = 0; i < 5; i++) if (WorkerModeBox(i).Contains(mouse)) hovered = i + RoleKeys.Length;
            return ":controls:" + workers + ":" + mask + ":" + hovered;
        }

        void DrawRoleFilters(Graphics g)
        {
            string title = activeSquad >= 0 ? "编队 " + (activeSquad + 1) % 10 : "当前选择";
            Label(g, title + " · " + selected.Count + " 名", 40, 788, 13, activeSquad >= 0 ? Art.SquadColor(activeSquad) : Art.Paper, true);
            for (int i = 0; i < RoleKeys.Length; i++)
            {
                Role role = Recruits[i];
                int count = selected.FindAll(u => u.Role == role).Count;
                RectangleF box = RoleFilterBox(i);
                Color accent = count == 0 ? Art.Edge : box.Contains(mouse) ? Art.Amber : Art.Jade;
                Art.Plaque(g, box.X, box.Y, box.Width, box.Height, count == 0 ? Art.Ink : Art.PanelLight, accent);
                Art.Icon(g, RoleIcon(role), box.X + 5, box.Y + 5, 16, count == 0 ? Art.Muted : accent);
                Label(g, count.ToString(), box.X + 23, box.Y + 5, 11, count == 0 ? Art.Muted : Art.Paper, true);
                Label(g, ShortRoles[i], box.X + 4, box.Y + 25, 10, count == 0 ? Art.Muted : Art.Paper);
                Label(g, RoleKeys[i].ToString(), box.X + 32, box.Y + 26, 9, accent);
            }
        }

        bool DrawWorkerModes(Graphics g)
        {
            int mask;
            int count = SelectedWorkers(out mask);
            if (count == 0) return false;
            Label(g, "村民自动分工", 776, 768, 15, Art.Paper, true, true);
            Label(g, "所选 " + count + " 名", 1033, 771, 11, Art.Muted);
            for (int i = 0; i < 5; i++)
            {
                var mode = (WorkerMode)i;
                RectangleF box = WorkerModeBox(i);
                bool available = battle.AutomationUnlocked(mode), active = (mask & (1 << i)) != 0;
                Color stroke = active ? Art.Amber : box.Contains(mouse) && available ? Art.Jade : Art.Edge;
                Art.Plaque(g, box.X, box.Y, box.Width, box.Height, active ? Art.C(0x424635) : available ? Art.PanelLight : Art.Ink, stroke);
                CenterText(g, Battle.WorkerModeName(mode), box.X + box.Width / 2, box.Y + 8, 12, active ? Art.Amber : available ? Art.Paper : Art.Muted, active);
            }
            string hint = battle.Age < Era.Workshop ? "工坊时代解锁单项派工，工业时代解锁均衡。" : battle.Age < Era.Industrial ? "工业时代解锁均衡。手动命令优先。" : "可分别设定。手动命令优先，空闲后恢复自动。";
            Label(g, hint, 776, 837, 11, Art.Muted);
            return true;
        }

        bool FilterByKey(Keys key)
        {
            int index = Array.IndexOf(RoleKeys, key);
            if (index < 0) return false;
            FilterSelectedRole(index, false);
            return true;
        }

        void SplitSelection()
        {
            selected.RemoveAll(u => !u.Active);
            if (otherHalf != null)
            {
                List<Unit> next = otherHalf.FindAll(u => u.Active);
                if (next.Count == 0) { battle.Alert("另一半目前没有可行动的单位"); return; }

                otherHalf = new List<Unit>(selected);
                selected.Clear();
                selected.AddRange(next);
                activeSquad = -1;
                battle.Alert("已切换到另一半 · " + selected.Count + " 名单位");
                return;
            }

            if (selected.Count < 2) { battle.Alert("至少选中两名单位才能平分"); return; }

            List<Unit> ordered = selected.OrderBy(u => u.Role).ToList();
            selected.Clear();
            otherHalf = new List<Unit>();
            for (int i = 0; i < ordered.Count; i++)
            {
                List<Unit> half = i % 2 == 0 ? selected : otherHalf;
                half.Add(ordered[i]);
            }
            activeSquad = -1;
            battle.Alert("已分为 " + selected.Count + " 名和 " + otherHalf.Count + " 名 · 再按 S 切换");
        }

        void FilterSelectedRole(int index, bool exclude)
        {
            if (selected.Count == 0) { battle.Alert("先选择一批己方单位"); return; }
            Role role = Recruits[index];
            int found = selected.FindAll(u => u.Role == role).Count;
            if (found == 0 || exclude && found == selected.Count)
            {
                battle.Alert(found == 0 ? "当前选择里没有" + Battle.RoleName(role) : "当前只选中了" + Battle.RoleName(role));
                return;
            }
            if (!exclude && found == selected.Count) return;
            selected.RemoveAll(u => exclude ? u.Role == role : u.Role != role);
            otherHalf = null;
            activeSquad = -1;
            battle.Alert(exclude ? "已排除" + Battle.RoleName(role) + " · 剩余 " + selected.Count + " 名" : "选中 " + selected.Count + " 名" + Battle.RoleName(role));
        }

        bool ClickRoleFilter(bool exclude)
        {
            if (selected.Count < 2) return false;
            for (int i = 0; i < RoleKeys.Length; i++)
            {
                if (!RoleFilterBox(i).Contains(mouse)) continue;
                FilterSelectedRole(i, exclude);
                return true;
            }
            return false;
        }

        bool ClickWorkerMode()
        {
            int ignored;
            if (SelectedWorkers(out ignored) == 0) return false;
            for (int i = 0; i < 5; i++)
            {
                if (!WorkerModeBox(i).Contains(mouse)) continue;
                battle.SetAutomation(selected, (WorkerMode)i);
                return true;
            }
            return false;
        }

        bool DrawControlTooltip(Graphics g)
        {
            if (selected.Count > 1)
                for (int i = 0; i < RoleKeys.Length; i++) if (RoleFilterBox(i).Contains(mouse))
                {
                    Hint(g, 40, 717, RoleKeys[i] + " 或左键只保留" + Battle.RoleName(Recruits[i]) + " · 右键排除这一类");
                    return true;
                }
            int ignored;
            if (SelectedWorkers(out ignored) == 0) return false;
            for (int i = 0; i < 5; i++) if (WorkerModeBox(i).Contains(mouse))
            {
                string text = battle.AutomationUnlocked((WorkerMode)i) ? ModeHelp[i] : i == 4 ? "工业时代解锁自动均衡。" : "工坊时代解锁自动分工。";
                Hint(g, 776, 717, text);
                return true;
            }
            return false;
        }

        static string NodeStatus(Deposit deposit)
        {
            string name = deposit.Type == Resource.Food ? "谷地" : deposit.Type == Resource.Wood ? "林地" : "石矿";
            if (deposit.Regeneration == Renewal.Sowing) return name + " · 补种中";
            if (deposit.Regeneration == Renewal.Growing) return name + " · 生长中";
            if (deposit.NeedsReplant) return name + " · 待补种";
            return deposit.Stock == 0 ? "石矿 · 已采空" : name;
        }
    }
}
