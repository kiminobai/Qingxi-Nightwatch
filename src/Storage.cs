using System;
using System.Drawing;

namespace Qingxi
{
    partial class Battle
    {
        public const int BaseStorage = 300, WarehouseStorage = 200, HousePopulation = 8;
        public int StorageLimit { get { return BaseStorage + WarehouseStorage * CountCompleted(BuildingType.Warehouse); } }
        public int PopulationLimit { get { return UnitCap + HousePopulation * CountCompleted(BuildingType.House); } }

        int CountCompleted(BuildingType type)
        {
            int count = 0;
            foreach (Building building in Buildings)
                if (!building.Enemy && building.Type == type && building.Alive && building.Ready) count++;
            return count;
        }

        int Store(Resource resource, int amount)
        {
            int index = (int)resource;
            int stored = Math.Min(amount, Math.Max(0, StorageLimit - Bank[index]));
            Bank[index] += stored;
            return stored;
        }

        Building StorageNear(PointF point)
        {
            Building nearest = Hall;
            float best = DistanceSquared(Hall.Pos, point);
            foreach (Building building in Buildings)
            {
                if (building.Enemy || building.Type != BuildingType.Warehouse || !building.Alive || !building.Ready) continue;
                float distance = DistanceSquared(building.Pos, point);
                if (distance >= best) continue;
                best = distance;
                nearest = building;
            }
            return nearest;
        }
    }
}
