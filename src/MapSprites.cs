using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;

namespace Qingxi
{
    sealed class MapSprites : IDisposable
    {
        readonly Dictionary<int, Bitmap> deposits = new Dictionary<int, Bitmap>();
        readonly Dictionary<int, Bitmap> buildings = new Dictionary<int, Bitmap>();
        readonly Dictionary<int, Bitmap> units = new Dictionary<int, Bitmap>();
        readonly Dictionary<int, Bitmap> equipment = new Dictionary<int, Bitmap>();
        readonly Dictionary<int, Bitmap> squadBadges = new Dictionary<int, Bitmap>();
        float scale;

        public void Prepare(float scale)
        {
            if (this.scale == scale) return;
            Clear();
            this.scale = scale;
        }

        public void Draw(Graphics g, Deposit deposit, PointF position)
        {
            int stock = deposit.Stock;
            if (stock > 0 && deposit.Type != Resource.Wood) stock = 1;
            else if (stock >= 100) stock = 100;
            else if (stock >= 48) stock = 48;
            else if (stock > 0) stock = 1;
            int key = ((int)deposit.Type * 3 + (int)deposit.Regeneration) * 101 + stock;
            Bitmap sprite;
            if (!deposits.TryGetValue(key, out sprite))
            {
                sprite = Bake(104, 112, 52, 80, surface => Art.ResourceSprite(surface, new Deposit { Stock = stock, Type = deposit.Type, Regeneration = deposit.Regeneration }));
                deposits.Add(key, sprite);
            }
            Blit(g, sprite, position.X - 52 * scale, position.Y - 80 * scale);
        }

        public void Draw(Graphics g, Building building, PointF position)
        {
            int stage = !building.Alive ? 0 : building.Ready ? 9 + (int)building.Crop : 1 + (int)(building.Progress * 8);
            int key = ((int)building.Type * 12 + stage) * 2 + (building.Enemy ? 1 : 0);
            Bitmap sprite;
            if (!buildings.TryGetValue(key, out sprite))
            {
                var appearance = new Building { Type = building.Type, Radius = building.Radius, Hp = stage == 0 ? 0 : 1, Progress = stage >= 9 ? 1 : Math.Max(0, (stage - 1) / 8f), Crop = building.Crop, Enemy = building.Enemy };
                sprite = Bake(136, 126, 65, 91, surface => Art.BuildingSprite(surface, appearance));
                buildings.Add(key, sprite);
            }
            Blit(g, sprite, position.X - 65 * scale, position.Y - 91 * scale);
        }

        enum ActionPose { Ready, Working, Cargo, Carrying }

        public void Draw(Graphics g, Equipment item, PointF position)
        {
            int key = (int)item.Kind * 4 + item.Tier;
            Bitmap sprite;
            if (!equipment.TryGetValue(key, out sprite))
            {
                sprite = Bake(32, 34, 16, 21, surface => Art.GearSprite(surface, item));
                equipment.Add(key, sprite);
            }
            Blit(g, sprite, position.X - scale * 16, position.Y - scale * 21);
        }

        public void Draw(Graphics g, Unit unit, PointF position, bool selected, float time)
        {
            Art.UnitGround(g, position, selected, scale);
            bool left = !unit.Down && unit.Facing < 0, flash = !unit.Down && unit.Hit > .075f;
            float stride = !unit.Down && unit.Moving ? (float)Math.Sin(unit.Stride) : 0;
            int step = stride > .45f ? 1 : stride < -.45f ? -1 : 0;
            var pose = ActionPose.Ready;
            if (!unit.Down)
            {
                var renewal = unit.Job == Job.Replant ? unit.Target as Deposit : null;
                if (unit.Passenger != null) pose = ActionPose.Carrying;
                else if (unit.Cargo > 0) pose = ActionPose.Cargo;
                else if (unit.Role == Role.Worker && (unit.Job == Job.Gather || unit.Job == Job.Farm || (renewal != null && renewal.Regeneration != Renewal.Growing))) pose = ActionPose.Working;
            }
            int frame = pose == ActionPose.Working ? 1 + (int)Math.Round(Math.Sin(time * 10)) : !unit.Down && !unit.Ranged && unit.Swing > .1f ? 1 : 0;
            int key = (int)unit.Role | (left ? 16 : 0) | (flash ? 32 : 0) | (unit.Down ? 64 : 0) | ((step + 1) << 7) | ((int)pose << 9) | (frame << 11) | (unit.EquipmentEra << 13);
            Bitmap sprite;
            if (!units.TryGetValue(key, out sprite))
            {
                var appearance = new Unit { Role = unit.Role, Down = unit.Down, Facing = left ? -1 : 1, Hit = flash ? 1 : 0, EquipmentEra = unit.EquipmentEra,
                    Stride = step * 1.15f, Moving = step != 0, Job = pose == ActionPose.Working ? Job.Gather : Job.Idle,
                    Cargo = pose == ActionPose.Cargo ? 1 : 0, Passenger = pose == ActionPose.Carrying ? unit : null,
                    Swing = pose == ActionPose.Working ? 0 : frame * .17f };
                sprite = Bake(58, 55, 27, 44, surface => Art.UnitSprite(surface, appearance, (frame - 1) * 6));
                units.Add(key, sprite);
            }
            Blit(g, sprite, position.X - 27 * scale, position.Y - (44 - stride * .5f) * scale);
        }

        public void DrawSquadBadge(Graphics g, PointF position, int slot, bool active)
        {
            int key = slot + (active ? 10 : 0);
            Bitmap sprite;
            if (!squadBadges.TryGetValue(key, out sprite))
            {
                sprite = Bake(22, 20, 11, 11, surface => Art.SquadBadge(surface, slot, active));
                squadBadges.Add(key, sprite);
            }
            Blit(g, sprite, position.X - 11 * scale, position.Y - 11 * scale);
        }

        Bitmap Bake(int width, int height, int centerX, int centerY, Action<Graphics> draw)
        {
            var bitmap = new Bitmap((int)Math.Ceiling(width * scale), (int)Math.Ceiling(height * scale), PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bitmap))
            {
                Art.Setup(g);
                g.ScaleTransform(scale, scale);
                g.TranslateTransform(centerX, centerY);
                draw(g);
            }
            return bitmap;
        }

        static void Blit(Graphics g, Bitmap sprite, float x, float y)
        {
            g.DrawImage(sprite, (int)Math.Round(x), (int)Math.Round(y), sprite.Width, sprite.Height);
        }

        public void Dispose() { Clear(); }

        void Clear()
        {
            foreach (Bitmap sprite in deposits.Values) sprite.Dispose();
            foreach (Bitmap sprite in buildings.Values) sprite.Dispose();
            foreach (Bitmap sprite in units.Values) sprite.Dispose();
            foreach (Bitmap sprite in equipment.Values) sprite.Dispose();
            foreach (Bitmap sprite in squadBadges.Values) sprite.Dispose();
            deposits.Clear(); buildings.Clear(); units.Clear(); equipment.Clear(); squadBadges.Clear();
        }
    }
}
