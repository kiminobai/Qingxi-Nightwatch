using System;
using System.Collections.Generic;
using System.Drawing;

namespace Qingxi
{
    enum WorkerMode { Manual, Wood, Stone, Food, Balanced }
    enum Renewal { None, Sowing, Growing }

    partial class Battle
    {
        public static string WorkerModeName(WorkerMode mode)
        {
            switch (mode)
            {
                case WorkerMode.Wood: return "木材";
                case WorkerMode.Stone: return "石料";
                case WorkerMode.Food: return "粮食";
                case WorkerMode.Balanced: return "均衡";
                default: return "手动";
            }
        }

        public bool AutomationUnlocked(WorkerMode mode)
        {
            return mode == WorkerMode.Manual || Age >= (mode == WorkerMode.Balanced ? Era.Industrial : Era.Workshop);
        }

        public int SetAutomation(List<Unit> selection, WorkerMode mode)
        {
            if (!AutomationUnlocked(mode))
            {
                Alert(mode == WorkerMode.Balanced ? "工业时代解锁自动均衡" : "工坊时代解锁村民自动分工");
                return 0;
            }

            int count = 0;
            foreach (Unit worker in selection)
            {
                if (!worker.Active || worker.Role != Role.Worker) continue;
                worker.Automation = mode;
                worker.NextAutoCheck = 0;
                if (worker.Passenger == null && (worker.AutoTask || (mode != WorkerMode.Manual &&
                    (worker.Job == Job.Idle || worker.Job == Job.Gather || worker.Job == Job.Farm || worker.Job == Job.Replant))))
                    Idle(worker);
                count++;
            }
            Alert(count == 0 ? "先选中村民" : mode == WorkerMode.Manual ? count + " 名村民停止自动派工" : count + " 名村民 · 自动" + WorkerModeName(mode));
            if (count > 0) EventSound = "command";
            return count;
        }

        void TryAutomaticWork(Unit worker)
        {
            if (worker.Automation == WorkerMode.Manual || Elapsed < worker.NextAutoCheck) return;
            worker.NextAutoCheck = Elapsed + 1.4f;

            object target = null;
            PointF destination = PointF.Empty;
            if (worker.Automation == WorkerMode.Balanced)
            {
                float bestNeed = float.MaxValue;
                for (int i = 0; i < Bank.Length; i++)
                {
                    Resource resource = (Resource)i;
                    float priority = StockPriority(resource);
                    if (priority >= bestNeed) continue;
                    PointF position;
                    object found = FindWork(worker, resource, out position);
                    if (found == null) continue;
                    bestNeed = priority;
                    target = found;
                    destination = position;
                }
            }
            else target = FindWork(worker, (Resource)((int)worker.Automation - 1), out destination);

            if (target == null) return;
            Deposit deposit = target as Deposit;
            Job job = deposit == null ? Job.Farm : deposit.NeedsReplant ? Job.Replant : Job.Gather;
            Assign(worker, job, target, destination);
            worker.AutoTask = true;
            worker.ReviewWorkAt = Elapsed + 15f;
        }

        float StockPriority(Resource resource)
        {
            float priority = Bank[(int)resource] / (resource == Resource.Stone ? 72f : 110f);
            foreach (Unit unit in Units)
            {
                if (!unit.Active || !unit.AutoTask) continue;
                Deposit deposit = unit.Target as Deposit;
                Building building = unit.Target as Building;
                if ((deposit != null && deposit.Type == resource) || (building != null && Produces(building, resource))) priority += .29f;
            }
            return priority;
        }

        object FindWork(Unit worker, Resource resource, out PointF destination)
        {
            object target = null;
            destination = PointF.Empty;
            if (Bank[(int)resource] >= StorageLimit) return null;
            float best = float.MaxValue;
            foreach (Building site in Buildings)
            {
                if (!site.Alive || !site.Ready || !Produces(site, resource)) continue;
                if (site.Type == BuildingType.Quarry && (site.Ore == null || site.Ore.Stock == 0)) continue;
                float score = WorkDistance(worker.Pos, site.Pos, site) - 74;
                if (score >= best) continue;
                best = score;
                target = site;
                destination = site.Pos;
            }
            foreach (Deposit deposit in Deposits)
            {
                if (deposit.Type != resource || (deposit.Stock == 0 && !deposit.CanRenew)) continue;
                float score = WorkDistance(worker.Pos, deposit.Pos, deposit) + (deposit.NeedsReplant ? 50 : 0);
                if (score >= best) continue;
                best = score;
                target = deposit;
                destination = deposit.Pos;
            }
            return target;
        }

        static bool Produces(Building site, Resource resource)
        {
            return resource == Resource.Wood ? site.Type == BuildingType.Grove : resource == Resource.Stone ? site.Type == BuildingType.Quarry : site.Type == BuildingType.Farm;
        }

        float WorkDistance(PointF from, PointF point, object target)
        {
            float score = Distance(from, point) + Distance(StorageNear(point).Pos, point) * .55f;
            foreach (Unit worker in Units)
                if (worker.Active && worker.Role == Role.Worker && worker.Target == target) score += 95;
            return score;
        }

        static void SwitchResourceJob(Unit worker, Job job, Deposit deposit)
        {
            bool automatic = worker.AutoTask;
            Assign(worker, job, deposit, deposit.Pos);
            worker.AutoTask = automatic;
        }

        void TendRenewal(Unit worker, float dt)
        {
            var deposit = worker.Target as Deposit;
            if (worker.Cargo > 0) { DepositCargo(worker, dt); return; }
            if (deposit == null || !deposit.CanRenew) { Idle(worker); return; }
            if (!Approach(worker, deposit.Pos, deposit.Radius + 18, dt)) return;
            if (deposit.Regeneration == Renewal.Growing) return;
            if (deposit.Stock >= deposit.Capacity) { SwitchResourceJob(worker, Job.Gather, deposit); return; }
            deposit.Regeneration = Renewal.Sowing;
            deposit.RenewalProgress += dt / 1.8f;
            if (deposit.RenewalProgress < 1) return;
            deposit.Regeneration = Renewal.Growing;
            deposit.RenewalProgress = 0;
        }

        void UpdateResourceNodes(float dt)
        {
            foreach (Deposit deposit in Deposits)
            {
                if (deposit.Regeneration == Renewal.Growing)
                {
                    float seconds = (deposit.Type == Resource.Wood ? 9 : 8) - (HasTech(Tech.Cultivation) ? 2 : 0);
                    deposit.RenewalProgress += dt / seconds;
                    if (deposit.RenewalProgress < 1) continue;

                    deposit.Stock = Math.Min(deposit.Capacity, deposit.Stock + (deposit.Type == Resource.Wood ? 58 : 50));
                    deposit.Regeneration = Renewal.None;
                    deposit.RenewalProgress = 0;
                    foreach (Unit worker in Units)
                        if (worker.Job == Job.Replant && worker.Target == deposit) SwitchResourceJob(worker, Job.Gather, deposit);
                    AddEffect(deposit.Pos, deposit.Pos, 1.1f, EffectKind.Text, "补种成熟");
                }
                else if (deposit.Regeneration == Renewal.None && deposit.Type == Resource.Wood && deposit.Stock < deposit.Capacity)
                {
                    deposit.Regrowth += dt;
                    if (deposit.Regrowth < 3.5f) continue;
                    deposit.Regrowth -= 3.5f;
                    deposit.Stock++;
                }
            }
        }
    }
}
