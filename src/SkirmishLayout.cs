using System.Drawing;

namespace Qingxi
{
    sealed class SkirmishRoute
    {
        public readonly string Name;
        public readonly PointF Entry, Marker, Exit;

        public SkirmishRoute(string name, PointF entry, PointF marker, PointF exit)
        {
            Name = name;
            Entry = entry;
            Marker = marker;
            Exit = exit;
        }
    }

    sealed class SkirmishLayout
    {
        public static readonly SkirmishLayout Redwater = new SkirmishLayout(
            new PointF(469,327), new PointF(1433,470), new PointF(1152,296), new PointF(1136,667),
            new[] { new PointF(1025,238), new PointF(1026,723), new PointF(1358,457) },
            new[] { BridgeRoute("北桥", 272), BridgeRoute("南桥", 688) }, 0, 905);

        public static readonly SkirmishLayout Qingxi = new SkirmishLayout(
            new PointF(467,192), new PointF(1430,496), new PointF(1096,252), new PointF(1130,627),
            new[] { new PointF(1007,232), new PointF(1016,576), new PointF(1340,480) },
            new[] {
                new SkirmishRoute("东侧驿道", new PointF(890,287), new PointF(802,297), new PointF(727,308)),
                new SkirmishRoute("东南河谷", new PointF(895,510), new PointF(819,485), new PointF(721,445))
            }, 0, 875);

        public static readonly SkirmishLayout Bridges = new SkirmishLayout(
            new PointF(470,341), new PointF(1412,251), new PointF(1226,675), new PointF(1154,369),
            new[] { new PointF(985,219), new PointF(955,754), new PointF(1339,268) },
            new[] { BridgeRoute("北桥", 272), BridgeRoute("南桥", 688) }, 1, 905);

        public static readonly SkirmishLayout Ridge = new SkirmishLayout(
            new PointF(490,360), new PointF(1422,490), new PointF(1236,256), new PointF(1224,697),
            new[] { new PointF(1138,237), new PointF(1139,683), new PointF(1348,472) },
            new[] {
                new SkirmishRoute("北山口", new PointF(1154,283), new PointF(950,272), new PointF(748,272)),
                new SkirmishRoute("南山口", new PointF(1154,661), new PointF(961,672), new PointF(750,674))
            }, 0, 1115);

        public readonly PointF PlayerBarracks, Headquarters, Warehouse, Barracks;
        public readonly PointF[] Towers;
        public readonly SkirmishRoute[] Routes;
        public readonly int WarehouseLane, RivalLine;

        SkirmishLayout(PointF playerBarracks, PointF headquarters, PointF warehouse, PointF barracks,
            PointF[] towers, SkirmishRoute[] routes, int warehouseLane, int rivalLine)
        {
            PlayerBarracks = playerBarracks;
            Headquarters = headquarters;
            Warehouse = warehouse;
            Barracks = barracks;
            Towers = towers;
            Routes = routes;
            WarehouseLane = warehouseLane;
            RivalLine = rivalLine;
        }

        static SkirmishRoute BridgeRoute(string name, int y)
        {
            return new SkirmishRoute(name, new PointF(930, y), new PointF(830, y), new PointF(738, y));
        }
    }
}
