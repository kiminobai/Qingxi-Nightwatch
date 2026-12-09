using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Media;
using System.Reflection;
using System.Windows.Forms;

namespace Qingxi
{
    sealed partial class GameForm : Form
    {
        const int ViewWidth = 1440, ViewHeight = 900, MapX = 24, MapY = 100, MapWidth = 1088, MapHeight = 640;
        static readonly RectangleF Map = new RectangleF(MapX, MapY, MapWidth, MapHeight);
        static readonly RectangleF Minimap = new RectangleF(1150, 141, 246, 126);
        static readonly RectangleF View = new RectangleF(0, 0, ViewWidth, ViewHeight);
        static readonly RectangleF Begin = new RectangleF(78, 554, 239, 59), Guide = new RectangleF(484, 554, 141, 59);
        static readonly RectangleF PauseBox = new RectangleF(1266, 23, 74, 44), SoundBox = new RectangleF(1350, 23, 44, 44);
        static readonly RectangleF Early = new RectangleF(1150, 663, 246, 34);
        static readonly RectangleF OverlayPrimary = new RectangleF(466, 545, 508, 49), OverlayLeft = new RectangleF(466, 610, 247, 43), OverlayRight = new RectangleF(727, 610, 247, 43);
        static readonly string[] ResourceIcons = { "wood", "stone", "food" };
        static readonly Color[] ResourceColors = { Art.C(0xe0af78), Art.C(0xb8c4c4), Art.C(0xe8cd83) };
        static readonly BuildingType[] Plans = { BuildingType.Tower, BuildingType.Wall, BuildingType.Barracks, BuildingType.Clinic, BuildingType.Farm, BuildingType.Grove, BuildingType.Quarry, BuildingType.Pulse, BuildingType.Warehouse, BuildingType.House };
        static readonly Role[] Recruits = { Role.Worker, Role.Guard, Role.Archer, Role.Medic, Role.Pikeman, Role.Crossbowman, Role.Engineer };
        static readonly string[] RecruitKeys = { "Q", "E", "F", "H", "U", "I", "K" };
        static readonly Tech[] Technologies = { Tech.Cultivation, Tech.Ironwork, Tech.Medicine, Tech.Engineering };
        static readonly string[] TechDetails = { "农田与林场成熟更快、产量更高", "所有战斗兵种的基础伤害提升", "扩大自动救援范围，医庐疗程缩至 5 秒", "待命或随队时自动维修，提高修理量" };
        static readonly string[] TechIcons = { "farm", "swords", "medic", "repair" };
        static readonly string[] TabNames = { "建造", "招募", "科技 T" };
        enum CommandTab { Build, Recruit, Research }

        Bitmap terrain = Art.Terrain(Battlefield.Stages[0]);
        Battlefield terrainField = Battlefield.Stages[0];
        readonly Bitmap cover;
        readonly MapSprites sprites = new MapSprites();
#if !MACOS
        readonly Icon windowIcon;
#endif
        readonly bool runTimer;
        readonly Timer timer = new Timer { Interval = 8 };
#if MACOS
        protected override Timer FrameTimer => timer;
#endif
        readonly Stopwatch watch = Stopwatch.StartNew();
        readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        readonly List<Unit> selected = new List<Unit>();
        readonly HashSet<Keys> arrows = new HashSet<Keys>();
        readonly List<Unit>[] squads = new List<Unit>[10];
        readonly List<object> mapObjects = new List<object>(96);
        readonly Tones tones = new Tones();
        sealed class HudLayer : IDisposable
        {
            public Bitmap Image;
            public string Key;
            public void Dispose() { if (Image != null) Image.Dispose(); }
        }
        readonly HudLayer headerLayer = new HudLayer(), briefLayer = new HudLayer(), commandLayer = new HudLayer(), sidebarLayer = new HudLayer(), trainingLayer = new HudLayer();
        enum Pan { None, Grab, RightPending, Overview }
        Pan pan;
        MouseButtons grabButton;
        Bitmap terrainPixels, mapPixels, coverPixels, boardPixels;
        Battle battle;
        Building selectedBuilding, focusedBarracks, focusedClinic;
        BuildingType trainingQueueType = BuildingType.Barracks;
        Deposit selectedDeposit;
        Unit inspected;
        bool menu = true, paused, guide, muted, dragging, dragMoved, appendSelection, attackCursor, mouseInClient;
        CommandTab commandTab;
        PointF mouse = new PointF(-50, -50), dragStart;
        PointF camera, grabPoint, renderOrigin;
        const float MaximumZoom = 1.8f;
        float zoom = 1;
        float CameraWidth { get { return MapWidth / zoom; } }
        float CameraHeight { get { return MapHeight / zoom; } }
        float viewTime, renderScale, simulationDebt, motionBlend;
        int activeSquad = -1, lastRecall = -1;
        long lastRecallTime;
        long lastTick;

        public GameForm(bool runTimer, string saveDirectory = null)
        {
            Text = "青溪守夜";
            this.runTimer = runTimer;
#if MACOS
            string dataDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Library", "Application Support", "Qingxi Nightwatch");
#else
            string dataDirectory = AppDomain.CurrentDomain.BaseDirectory;
#endif
            saves = new SaveStore(saveDirectory ?? Path.Combine(dataDirectory, "存档"));
            RefreshSlots();
            RefreshStageProgress();
#if !MACOS
            windowIcon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (windowIcon != null) Icon = windowIcon;
#endif
            BackColor = Art.Ink;
            StartPosition = FormStartPosition.CenterScreen;
            var area = Screen.PrimaryScreen.WorkingArea;
            float fit = Math.Min(1, Math.Min((area.Width - 72) / (float)ViewWidth, (area.Height - 84) / (float)ViewHeight));
            ClientSize = new Size((int)(ViewWidth * Math.Max(.62f, fit)), (int)(ViewHeight * Math.Max(.62f, fit)));
            MinimumSize = new Size(820, 550);
            AutoScaleMode = AutoScaleMode.None;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Qingxi.Cover"))
                if (stream != null) using (var source = new Bitmap(stream)) cover = new Bitmap(source);
            timer.Tick += delegate
            {
                if ((watch.ElapsedTicks - lastTick) / (double)Stopwatch.Frequency >= .013) Frame();
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Dispose();
                CloseArenaSetup();
                terrain.Dispose(); if (cover != null) cover.Dispose();
                if (terrainPixels != null) terrainPixels.Dispose();
                if (mapPixels != null) mapPixels.Dispose();
                if (coverPixels != null) coverPixels.Dispose();
                if (boardPixels != null) boardPixels.Dispose();
                sprites.Dispose();
                headerLayer.Dispose(); briefLayer.Dispose(); commandLayer.Dispose(); sidebarLayer.Dispose(); trainingLayer.Dispose();
                foreach (Font font in fonts.Values) font.Dispose();
                tones.Dispose();
            }
            base.Dispose(disposing);
#if !MACOS
            if (disposing && windowIcon != null) windowIcon.Dispose();
#endif
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (runTimer) timer.Start();
        }

        void ResetBattle(int stage, ArenaSettings settings = null)
        {
            battle = new Battle(stage, settings: settings);
            campaignId = Guid.NewGuid();
            Array.Clear(squads, 0, squads.Length);
            Array.Clear(squadAssignedAt, 0, squadAssignedAt.Length);
            squadAssignment = 0;
            ResetBattleView();
        }

        void AdvanceCampaign()
        {
            if (!battle.HasNextStage) { if (battle.IsSkirmish) RestartCurrentStage(); else StartStage(0); return; }
            battle = new Battle(battle.StageIndex + 1, battle);
            for (int i = 0; i < squads.Length; i++)
            {
                if (squads[i] == null) continue;
                List<Unit> old = squads[i];
                squads[i] = battle.Units.FindAll(unit => old.Exists(member => member.Id == unit.Id));
            }
            ResetBattleView();
            SaveAutomaticCheckpoint();
        }

        void ResetBattleView()
        {
            UpdateTerrain();
            waveReportOpen = false;
            defeatCheckpoints.Clear();
            saveStatus = "";
            savePicker = SavePicker.None;
            CloseStagePicker();
            menu = false; paused = false; guide = false; placement = null; dragging = false;
            ResetStory();
            commandTab = CommandTab.Build;
            focusedBarracks = focusedClinic = null;
            trainingQueueType = BuildingType.Barracks;
            zoom = battle.Arena == null ? 1 : .85f;
            camera = PointF.Empty;
            if (battle.StageIndex > 0) CenterCamera(battle.Hall.Pos);
            simulationDebt = 0; motionBlend = 1; lastRecall = -1; ClearPan();
            ClearSelection();
            Invalidate();
        }

        void UpdateTerrain()
        {
            if (terrainField == battle.Field) return;
            Bitmap next = Art.Terrain(battle.Field);
            terrain.Dispose();
            terrain = next;
            terrainField = battle.Field;
            if (terrainPixels != null) terrainPixels.Dispose();
            if (mapPixels != null) mapPixels.Dispose();
            terrainPixels = mapPixels = null;
        }

        void OpenMenu()
        {
            menu = true;
            waveReportOpen = false;
            defeatCheckpoints.Clear();
            guide = false;
            paused = false;
            storyOpen = false;
            savePicker = SavePicker.None;
            CloseStagePicker();
            placement = null;
            dragging = false;
            ClearPan();
            ClearSelection();
            RefreshSlots();
            Invalidate();
        }

        void Frame()
        {
            long now = watch.ElapsedTicks;
            float dt = (float)Math.Min(.12, (now - lastTick) / (double)Stopwatch.Frequency);
            lastTick = now;
            if (!BattleFlowing) return;

            viewTime += dt;
            simulationDebt += dt;
            const float step = 1f / 60;
            int clearedBefore = battle.Cleared;
            bool hadReport = HasWaveReport;
            while (simulationDebt >= step)
            {
                battle.Tick(step);
                simulationDebt -= step;
                if (battle.Cleared > clearedBefore) break;
            }
            RevealChapter();
            if (battle.Phase == Phase.Lost) FindDefeatCheckpoints();
            if (!hadReport && HasWaveReport) OpenWaveReport();
            motionBlend = Math.Min(1, simulationDebt / step);
            if (BattleFlowing && !dragging && pan == Pan.None)
            {
                PanByArrows(dt * 485);
#if !MACOS
                PanByMouse(dt);
#endif
            }
            selected.RemoveAll(u => !u.Active);
            if (battle.PlayerEliminated) placement = null;
            if (activeSquad >= 0 && squads[activeSquad] != null)
                foreach (Unit member in squads[activeSquad])
                    if (member.Active && !selected.Contains(member)) selected.Add(member);
            if (selectedBuilding != null && !selectedBuilding.Alive) selectedBuilding = null;
            if (battle.Cleared > clearedBefore) SaveAutomaticCheckpoint();
            if (!muted && battle.EventSound != "") tones.Play(battle.EventSound);
            battle.EventSound = "";
            if (WindowState != FormWindowState.Minimized) Invalidate();
        }

        bool Finished { get { return battle != null && (battle.Phase == Phase.Won || battle.Phase == Phase.Lost); } }
        bool BattleFlowing { get { return !menu && !paused && !guide && !storyOpen && !waveReportOpen && savePicker == SavePicker.None && !Finished; } }
        float ViewScale { get { return Math.Min(ClientSize.Width / (float)ViewWidth, ClientSize.Height / (float)ViewHeight); } }
        PointF ViewOffset { get { return new PointF((ClientSize.Width - ViewWidth * ViewScale) / 2, (ClientSize.Height - ViewHeight * ViewScale) / 2); } }
        PointF ToView(Point p) { return new PointF((p.X - ViewOffset.X) / ViewScale, (p.Y - ViewOffset.Y) / ViewScale); }
        PointF World(PointF p) { return new PointF(camera.X + (p.X - MapX) / zoom, camera.Y + (p.Y - MapY) / zoom); }
        PointF ScreenPoint(PointF p) { return new PointF(MapX + (p.X - camera.X) * zoom, MapY + (p.Y - camera.Y) * zoom); }

        void MoveCamera(float x, float y)
        {
            camera = new PointF(Math.Max(0, Math.Min(battle.Field.Width - CameraWidth, x)),
                Math.Max(0, Math.Min(battle.Field.Height - CameraHeight, y)));
        }

        void CenterCamera(PointF point)
        {
            MoveCamera(point.X - CameraWidth / 2, point.Y - CameraHeight / 2);
        }

        float ClampZoom(float value)
        {
            float minimum = Math.Max(MapWidth / (float)battle.Field.Width, MapHeight / (float)battle.Field.Height);
            return Math.Max(minimum, Math.Min(MaximumZoom, value));
        }

        void ZoomMap(Point location, float steps)
        {
            if (!BattleFlowing || dragging || pan != Pan.None || steps == 0) return;
            PointF pointer = ToView(location);
            if (!Map.Contains(pointer)) return;
            float next = ClampZoom((float)(zoom * Math.Pow(1.17, steps)));
            if (next == zoom) return;
            PointF anchor = World(pointer);
            zoom = next;
            MoveCamera(anchor.X - (pointer.X - MapX) / zoom, anchor.Y - (pointer.Y - MapY) / zoom);
            Invalidate();
        }

        void PanByArrows(float speed)
        {
            int x = (arrows.Contains(Keys.Right) ? 1 : 0) - (arrows.Contains(Keys.Left) ? 1 : 0);
            int y = (arrows.Contains(Keys.Down) ? 1 : 0) - (arrows.Contains(Keys.Up) ? 1 : 0);
            if (x != 0 && y != 0) speed *= .7071f;
            if (x != 0 || y != 0) MoveCamera(camera.X + x * speed / zoom, camera.Y + y * speed / zoom);
        }

        void PanByMouse(float dt)
        {
            if (!mouseInClient) return;
            float x = 0, y = 0;
            if (Map.Contains(mouse))
            {
                x = MousePanAxis(mouse.X, Map.Left, Map.Right);
                y = MousePanAxis(mouse.Y, Map.Top, Map.Bottom);
            }
            float scale = ViewScale;
            PointF offset = ViewOffset;
            float px = offset.X + mouse.X * scale, py = offset.Y + mouse.Y * scale;
            const int windowBand = 14;
            if (px < windowBand) x = -1;
            else if (px >= ClientSize.Width - windowBand) x = 1;
            if (py < windowBand) y = -1;
            else if (py >= ClientSize.Height - windowBand) y = 1;
            if (x == 0 && y == 0) return;
            float speed = dt * 667 / Math.Max(1, (float)Math.Sqrt(x * x + y * y));
            MoveCamera(camera.X + speed * x / zoom, camera.Y + speed * y / zoom);
        }

        static float MousePanAxis(float value, float start, float end)
        {
            const float deadZone = .7f;
            float half = (end - start) / 2;
            float offset = (value - start) / half - 1;
            float beyond = Math.Abs(offset) - deadZone;
            return beyond > 0 ? Math.Sign(offset) * beyond / (1 - deadZone) : 0;
        }

        void PanFromOverview(PointF p)
        {
            CenterCamera(OverviewWorld(p));
        }

        PointF OverviewWorld(PointF p)
        {
            return new PointF((p.X - Minimap.X) / Minimap.Width * battle.Field.Width, (p.Y - Minimap.Y) / Minimap.Height * battle.Field.Height);
        }

        void ClearPan()
        {
            arrows.Clear();
            pan = Pan.None;
            mouse = new PointF(-50, -50);
            mouseInClient = false;
            Capture = false;
            Cursor = Cursors.Default;
        }

        Font FontFor(float size, bool bold, bool serif)
        {
            string key = size + (bold ? "b" : "r") + (serif ? "s" : "n");
            Font result;
            if (!fonts.TryGetValue(key, out result))
            {
                result = new Font(serif ? "SimSun" : "Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
                fonts[key] = result;
            }
            return result;
        }

        void Label(Graphics g, string text, float x, float y, float size, Color c, bool bold = false, bool serif = false)
        {
            using (var brush = new SolidBrush(c)) g.DrawString(text, FontFor(size, bold, serif), brush, x, y, StringFormat.GenericTypographic);
        }

        float Measure(Graphics g, string text, float size, bool bold = false)
        {
            return g.MeasureString(text, FontFor(size, bold, false), 2000, StringFormat.GenericTypographic).Width;
        }

        void CenterText(Graphics g, string text, float x, float y, float size, Color c, bool bold = false)
        {
            Label(g, text, x - Measure(g, text, size, bold) / 2, y, size, c, bold);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.Clear(Art.C(0x0c1513));
            g.TranslateTransform(ViewOffset.X, ViewOffset.Y);
            g.ScaleTransform(ViewScale, ViewScale);
            DrawView(g);
        }

        void DrawView(Graphics g)
        {
            Art.Setup(g);
            using (Matrix transform = g.Transform)
            {
                renderScale = transform.Elements[0];
                renderOrigin = new PointF(transform.OffsetX, transform.OffsetY);
            }
            g.SetClip(View, CombineMode.Intersect);
            if (menu) DrawMenu(g); else DrawGame(g);
            if (savePicker != SavePicker.None) DrawSavePicker(g);
            else if (guide) DrawGuide(g);
            else if (menu && stagePickerOpen) DrawStagePicker(g);
            else if (waveReportOpen) DrawWaveReport(g);
            else if (!menu && storyOpen && !Finished) DrawStory(g);
            else if (!menu && (paused || Finished)) DrawOverlay(g);
        }

        void Button(Graphics g, RectangleF box, string title, bool bright, bool enabled = true)
        {
            bool hover = box.Contains(mouse) && enabled;
            Color fill = !enabled ? Art.Panel : bright ? Art.C(hover ? 0xffd58c : 0xe8b46e) : Art.C(hover ? 0x304940 : 0x213730);
            Color line = bright && enabled ? Art.C(0xf8d191) : hover ? Art.C(0x6a8b77) : Art.Edge;
            Art.Plaque(g, box.X, box.Y, box.Width, box.Height, fill, line);
            CenterText(g, title, box.X + box.Width / 2, box.Y + box.Height / 2 - 10, 16, !enabled ? Art.Muted : bright ? Art.C(0x27312a) : Art.Paper, true);
        }

        void Brand(Graphics g, float x, float y, float size)
        {
            var state = g.Save(); g.TranslateTransform(x, y); g.ScaleTransform(size / 50, size / 50);
            Art.Poly(g, Art.C(0x182927), 25, 0, 46, 10, 46, 35, 25, 50, 4, 35, 4, 10);
            Art.Poly(g, Art.C(0x6e654c), 25, 2, 44, 11, 44, 34, 25, 47, 6, 34, 6, 11);
            Art.Poly(g, Art.C(0x243d35), 25, 4, 42, 12, 42, 33, 25, 45, 8, 33, 8, 12);
            Art.Poly(g, Art.Amber, 25, 11, 37, 22, 35, 24, 15, 24, 13, 22);
            Art.Rect(g, Art.Amber, 17, 26, 16, 9); Art.Rect(g, Art.C(0x243d35), 22, 27, 6, 8);
            Art.Line(g, Art.Amber, 1.4f, 14, 37, 36, 37);
            g.Restore(state);
        }

        Rectangle DeviceRect(RectangleF logical)
        {
            return Rectangle.FromLTRB((int)Math.Round(renderOrigin.X + logical.Left * renderScale), (int)Math.Round(renderOrigin.Y + logical.Top * renderScale),
                (int)Math.Round(renderOrigin.X + logical.Right * renderScale), (int)Math.Round(renderOrigin.Y + logical.Bottom * renderScale));
        }

        void DrawRaster(Graphics g, Bitmap bitmap, Rectangle destination, Point source, bool opaque = true)
        {
            var state = g.Save();
            g.ResetTransform();
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.CompositingMode = opaque ? CompositingMode.SourceCopy : CompositingMode.SourceOver;
            g.DrawImage(bitmap, destination, Math.Min(source.X, bitmap.Width - destination.Width), Math.Min(source.Y, bitmap.Height - destination.Height),
                destination.Width, destination.Height, GraphicsUnit.Pixel);
            g.Restore(state);
        }

        void DrawHud(Graphics g, HudLayer layer, RectangleF logical, string key, Action<Graphics> draw)
        {
            Rectangle screen = DeviceRect(logical);
            if (layer.Image == null || layer.Image.Size != screen.Size || layer.Key != key)
            {
                if (layer.Image == null || layer.Image.Size != screen.Size)
                {
                    layer.Dispose();
                    layer.Image = new Bitmap(screen.Width, screen.Height, PixelFormat.Format32bppPArgb);
                }
                layer.Key = key;
                using (var surface = Graphics.FromImage(layer.Image))
                {
                    surface.Clear(Color.Transparent);
                    Art.Setup(surface);
                    surface.TranslateTransform(renderOrigin.X - screen.Left, renderOrigin.Y - screen.Top);
                    surface.ScaleTransform(renderScale, renderScale);
                    draw(surface);
                }
            }
            DrawRaster(g, layer.Image, screen, Point.Empty, false);
        }

        static void ResizeRaster(ref Bitmap bitmap, Size size, Action<Graphics> draw)
        {
            if (bitmap != null && bitmap.Size == size) return;
            if (bitmap != null) bitmap.Dispose();
            bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                draw(g);
            }
        }

        void DrawMenu(Graphics g)
        {
            Rectangle screen = DeviceRect(View);
            ResizeRaster(ref coverPixels, screen.Size, backdrop =>
            {
                backdrop.ScaleTransform(screen.Width / (float)ViewWidth, screen.Height / (float)ViewHeight);
                DrawMenuBackground(backdrop);
            });
            DrawRaster(g, coverPixels, screen, Point.Empty);
            Brand(g, 79, 67, 54);
            Label(g, "青溪村", 147, 75, 17, Art.Paper, true);
            Label(g, "单人实时战略", 147, 102, 12, Art.Muted);
            Art.Rect(g, Art.Amber, 80, 263, 35, 2);
            Label(g, "守住村庄，接战友回家", 128, 250, 16, Art.Amber);
            Label(g, "青溪守夜", 74, 295, 95, Art.Paper, true, true);
            Label(g, "采集木材、石料和粮食，筑起防线。", 82, 441, 19, Art.Paper);
            Label(g, "接应倒下的战友，让他们康复归队。", 82, 478, 19, Art.Paper);
            DrawTitleActions(g);
            Art.Line(g, Art.A(99, Art.Paper), 1, 80, 809, 1360, 809);
#if MACOS
            Label(g, "单指点按选择或下令   /   按住拖动框选", 80, 830, 13, Art.Paper);
#else
            Label(g, "鼠标左键选择或框选   /   右键下令", 80, 830, 13, Art.Paper);
#endif
            string hint = (HasSlotFiles ? "ENTER  继续所选档位" : "ENTER  开始") + "   ·   L  关卡选择   ·   F1  指南";
            Label(g, hint, 1360 - Measure(g, hint, 13), 830, 13, Art.Paper);
        }

        void DrawMenuBackground(Graphics g)
        {
            if (cover != null)
            {
                float width = cover.Width * ViewHeight / (float)cover.Height;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(cover, new RectangleF((ViewWidth - width) / 2, 0, width, ViewHeight));
            }
            else Art.Gradient(g, Art.C(0x243d35), Art.C(0x0e1d1a), 0, 0, ViewWidth, ViewHeight, 30);
            Art.Gradient(g, Art.A(204, Art.C(0x101c1d)), Art.A(0, Art.Ink), 0, 0, 957, ViewHeight, 0);
            Art.Gradient(g, Art.A(0, Art.Ink), Art.A(196, Art.C(0x101918)), 0, 679, ViewWidth, 221, 90);
        }

        void DrawGame(Graphics g)
        {
            Rectangle screen = DeviceRect(View);
            ResizeRaster(ref boardPixels, screen.Size, backdrop =>
            {
                Art.Setup(backdrop);
                backdrop.ScaleTransform(screen.Width / (float)ViewWidth, screen.Height / (float)ViewHeight);
                Art.Gradient(backdrop, Art.C(0x1a3029), Art.C(0x101d1b), 0, 0, ViewWidth, ViewHeight, 90);
                Art.Rect(backdrop, Art.C(0x152521), 0, 0, ViewWidth, 84);
                Art.Line(backdrop, Art.Edge, 1, 0, 84, 1440, 84);
                Brand(backdrop, 26, 17, 51);
                Label(backdrop, "青溪守夜", 89, 17, 28, Art.Paper, true, true);
                Label(backdrop, "青溪村  /  村庄防守", 90, 53, 12, Art.Muted);
#if MACOS
                Label(backdrop, "点己方单位选择   ·   点空地、敌人或资源下令   ·   滚轮缩放   ·   S 平分", 25, 878, 13, Art.Muted);
                Label(backdrop, "按住拖动框选  ·  双指滑动移图  ·  ⌘ + 数字编队  ·  F1 指南", 741, 878, 13, Art.Muted);
#else
                Label(backdrop, "左键框选   ·   右键下令   ·   滚轮缩放   ·   G 进攻移动   ·   S 平分   ·   F1 指南", 25, 878, 13, Art.Muted);
                Label(backdrop, "鼠标离开战场中央即移图  ·  Ctrl + 数字编队  ·  数字选中", 741, 878, 13, Art.Muted);
#endif
            });
            DrawRaster(g, boardPixels, screen, Point.Empty);
            string resources = string.Join(",", battle.Bank) + ":" + battle.Population + ":" + battle.ReservedPopulation + ":" + battle.StorageLimit + ":" + battle.PopulationLimit;
            string header = resources + ":" + battle.Hall.Hp + ":" + (int)battle.Elapsed + ":" + paused + muted + PauseBox.Contains(mouse) + SoundBox.Contains(mouse);
            DrawHud(g, headerLayer, new RectangleF(329, 14, 1069, 60), header, DrawHeader);
            DrawMap(g);
            string brief = battle.StageIndex + ":" + battle.Wave + ":" + battle.Phase + ":" + battle.Enemies + ":" + (int)Math.Ceiling(battle.Countdown) + ":" +
                battle.Gathered + ":" + battle.Built + ":" + battle.Recovered + ":" + Early.Contains(mouse);
            if (battle.Arena != null) brief += ArenaBriefKey();
            else if (battle.IsSkirmish) brief += ":" + SkirmishBriefKey();
            DrawHud(g, briefLayer, new RectangleF(1129, 99, 289, 768), brief, DrawBrief);
            DrawOverview(g);
            Button(g, HoldButton, "Shift+S 守位", holdCursor, CanHoldSelection);
            if (HasWaveReport) Button(g, WaveReportButton, "F3 战报", false);
            string commands = CommandLayerKey(resources);
            Building barracks = commandTab == CommandTab.Recruit ? CurrentTrainingBuilding(BuildingType.Barracks) : null;
            Building clinic = commandTab == CommandTab.Recruit ? CurrentTrainingBuilding(BuildingType.Clinic) : null;
            string sidebarState = commands + TrainingQueueKey(barracks) + TrainingQueueKey(clinic);
            DrawHud(g, sidebarLayer, new RectangleF(1146, 280, 254, 278), sidebarState + (commandTab == CommandTab.Build ? ConstructionKey(false) : ""), DrawSidebarCommands);
            if (commandTab == CommandTab.Recruit)
            {
                Building building = trainingQueueType == BuildingType.Clinic ? clinic : barracks;
                TrainingOrder current = building != null && building.Training.Count > 0 ? building.Training[0] : null;
                int hoveredSlot = QueueSlotAt(mouse);
                bool overCancel = hoveredSlot >= 0 && CancelBox(hoveredSlot).Contains(mouse);
                string progress = current == null ? "" : ":" + (int)(100 * current.Progress) + ":" + building.ExitBlocked + ":" + hoveredSlot + ":" + overCancel;
                string queue = trainingQueueType + TrainingQueueKey(building) + progress + ":" +
                    TrainingTabBox(BuildingType.Barracks).Contains(mouse) + ":" + TrainingTabBox(BuildingType.Clinic).Contains(mouse);
                DrawHud(g, trainingLayer, new RectangleF(1147, 471, 252, 79), queue, draw => DrawTrainingQueue(draw, building));
            }
            else if (commandTab == CommandTab.Build)
                DrawHud(g, trainingLayer, new RectangleF(1147, 492, 252, 57), ConstructionKey(true), DrawConstructionQueue);
            DrawHud(g, commandLayer, new RectangleF(23, 756, 1090, 112), commands + ":" + battle.FarmFood + ":" + battle.Equipped + ":" + string.Join("\n", battle.Log), DrawCommands);
            string hint = battle.IsSkirmish ? "攻防对抗 · " + battle.Field.Name :
                "第 " + (battle.StageIndex + 1) + " 关 · " + battle.Field.Name + "   已抵御 " + battle.Cleared + " / " + battle.StageWaves + " 波";
            Label(g, hint, 1414 - Measure(g, hint, 13, true), 878, 13, Art.Amber, true);
            if (BattleFlowing) DrawTooltip(g);
        }

        string TrainingQueueKey(Building building)
        {
            if (building == null) return ":none";
            int order = 0;
            foreach (TrainingOrder item in building.Training) order = order * 16 + (int)item.Role;
            return ":" + battle.Buildings.IndexOf(building) + ":" + building.Ready + ":" + order;
        }

        string CommandLayerKey(string resources)
        {
            int slotStates = 0, hovered = -1;
            for (int i = 0; i < squads.Length; i++)
            {
                if (squads[i] != null && squads[i].Exists(u => !u.Dead)) slotStates |= 1 << i;
                if (SquadBox(i).Contains(mouse)) hovered = i;
            }
            if (commandTab == CommandTab.Research)
            {
                for (int i = 0; i < Technologies.Length; i++) if (TechBox(i).Contains(mouse)) hovered = 30 + i;
                if (EraBox.Contains(mouse)) hovered = 48;
            }
            else if (commandTab == CommandTab.Build)
            {
                for (int i = 0; i < Plans.Length; i++) if (PlanBox(i).Contains(mouse)) hovered = 10 + i;
            }
            else if (commandTab == CommandTab.Recruit)
            {
                for (int i = 0; i < Recruits.Length; i++) if (RecruitBox(i).Contains(mouse)) hovered = 20 + i;
            }
            for (int i = 0; i < TabNames.Length; i++) if (TabBox(i).Contains(mouse)) hovered = 40 + i;
            string detail = "";
            if (selected.Count == 1)
            {
                Unit u = selected[0];
                detail = u.Role + ":" + JobName(u) + ":" + u.Hp + ":" + u.Cargo + ":" + u.CargoType + ":" + u.Level + ":" + u.Experience + ":" +
                    (u.Weapon == null ? "" : u.Weapon.Name) + ":" + (u.Armor == null ? "" : u.Armor.Name);
            }
            else if (selected.Count > 1) detail = CountSelection();
            else if (selectedBuilding != null) detail = selectedBuilding.Type + ":" + selectedBuilding.Hp + ":" + (int)(100 * selectedBuilding.Progress) + ":" +
                battle.Units.FindAll(u => u.InClinic == selectedBuilding).Count + ":" + selectedBuilding.Rally.HasValue + ":" + CropStatus(selectedBuilding);
            else if (selectedDeposit != null) detail = selectedDeposit.Type + ":" + selectedDeposit.Stock + ":" + selectedDeposit.Regeneration;
            else if (inspected != null && !inspected.Dead) detail = inspected.Id + ":" + inspected.Hp + ":" + inspected.Down + (inspected.InClinic != null) + (inspected.Carrier != null);
            return resources + ":" + BuildingReady(BuildingType.Barracks) + ":" + BuildingReady(BuildingType.Clinic) + ":" + plan + ":" + hovered + ":" + slotStates + ":" + activeSquad + ":" + detail + ":" +
                commandTab + ":" + battle.Age + ":" + battle.Researching + ":" + (int)(battle.ResearchProgress * 100) + ":" +
                battle.HasTech(Tech.Cultivation) + battle.HasTech(Tech.Ironwork) + battle.HasTech(Tech.Medicine) + battle.HasTech(Tech.Engineering) + ControlPanelKey();
        }

        void DrawHeader(Graphics g)
        {
            int storage = battle.StorageLimit;
            for (int i = 0; i < 3; i++)
            {
                int x = 334 + i * 125;
                Art.Plaque(g, x, 17, 114, 52, Art.C(0x1b2f29), Art.Edge);
                Art.Icon(g, ResourceIcons[i], x + 9, 31, 24, ResourceColors[i]);
                Label(g, Battle.ResourceName((Resource)i), x + 43, 23, 11, Art.Muted);
                string stock = battle.Bank[i] + " / " + storage;
                Label(g, stock, x + 39, 40, 12, battle.Bank[i] >= storage ? Art.Amber : Art.Paper, true);
            }
            Art.Plaque(g, 710, 17, 102, 52, Art.C(0x1b2f29), Art.Edge);
            Art.Icon(g, "worker", 719, 31, 23, Art.Jade);
            Label(g, "村庄人口", 747, 23, 11, Art.Muted);
            int reserved = battle.ReservedPopulation;
            string people = battle.Population + (reserved > 0 ? "+" + reserved : "") + " / " + battle.PopulationLimit;
            Label(g, people, reserved > 0 ? 744 : 747, 40, reserved > 0 ? 13 : 15, Art.Paper, true);
            Art.Icon(g, "hall", 841, 22, 24, Art.Amber);
            Label(g, "议事堂耐久", 873, 24, 13, Art.Paper, true);
            string hp = battle.Hall.Hp + " / " + battle.Hall.MaxHp;
            Label(g, hp, 1135 - Measure(g, hp, 13), 24, 13, Art.Muted);
            DrawBar(g, 873, 52, 262, 6, battle.Hall.Hp / (float)battle.Hall.MaxHp, battle.Hall.Hp > battle.Hall.MaxHp / 3 ? Art.Jade : Art.Red);
            Label(g, Timestamp((int)battle.Elapsed), 1184, 38, 15, Art.Muted, true);
            Art.Plaque(g, PauseBox.X, PauseBox.Y, PauseBox.Width, PauseBox.Height, PauseBox.Contains(mouse) ? Art.PanelLight : Art.Panel, Art.Edge);
            Art.Icon(g, paused ? "play" : "pause", 1271, 33, 23, Art.Paper);
            Label(g, paused ? "继续" : "暂停", 1297, 37, 12, Art.Paper);
            Art.Plaque(g, SoundBox.X, SoundBox.Y, SoundBox.Width, SoundBox.Height, SoundBox.Contains(mouse) ? Art.PanelLight : Art.Panel, Art.Edge);
            Art.Icon(g, muted ? "mute" : "sound", 1360, 33, 24, Art.Muted);
        }

        static string Timestamp(int seconds) { return (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00"); }

        void DrawBar(Graphics g, float x, float y, float w, float h, float pct, Color fill)
        {
            Art.Rect(g, Art.C(0x1b2925), x, y, w, h);
            if (pct > 0) Art.Rect(g, fill, x, y, w * Math.Min(1, pct), h);
        }

        void DrawMap(Graphics g)
        {
            if (zoom == 1)
            {
                Rectangle screen = DeviceRect(Map);
                var terrainSize = new Size((int)Math.Ceiling(battle.Field.Width * renderScale), (int)Math.Ceiling(battle.Field.Height * renderScale));
                ResizeRaster(ref terrainPixels, terrainSize, raster => raster.DrawImage(terrain, new Rectangle(Point.Empty, terrainSize)));
                DrawRaster(g, terrainPixels, screen, new Point((int)Math.Round(camera.X * renderScale), (int)Math.Round(camera.Y * renderScale)));
            }
            var state = g.Save();
            g.SetClip(Map, CombineMode.Intersect);
            g.TranslateTransform(MapX - camera.X * zoom, MapY - camera.Y * zoom);
            g.ScaleTransform(zoom, zoom);
            g.InterpolationMode = InterpolationMode.Bilinear;
            var visible = new RectangleF(camera.X, camera.Y, CameraWidth, CameraHeight);
            if (zoom != 1)
            {
                var source = Rectangle.FromLTRB((int)Math.Floor(visible.Left), (int)Math.Floor(visible.Top),
                    Math.Min(terrain.Width, (int)Math.Ceiling(visible.Right)), Math.Min(terrain.Height, (int)Math.Ceiling(visible.Bottom)));
                g.DrawImage(terrain, source, source.X, source.Y, source.Width, source.Height, GraphicsUnit.Pixel);
            }
            visible.Inflate(100, 100);
            for (int i = 0; battle.Field.HasRiver && i < 42; i++)
            {
                float y = (i * 59 + viewTime * (8 + i % 3)) % battle.Field.Height;
                if (battle.Field.IsBridge(y)) continue;
                float x = battle.Field.RiverCenter(y) + ((i * 31) % 81) - 40;
                if (!visible.Contains(x, y)) continue;
                Art.Line(g, Art.A(37 + i % 4 * 5, Art.C(0x9ec3b3)), 1, x, y, x + 4 + i % 9, y - .5f);
            }
            if (battle.StageIndex == 0) Label(g, "西  溪", 47, 376, 17, Art.A(162, Art.Paper), false, true);
            for (int i = 0; i < battle.Field.PassCount; i++)
            {
                PointF pass = battle.Field.PassPoint(i);
                if (visible.Contains(pass)) Label(g, battle.Field.PassName(i), pass.X - 25, pass.Y - 39, 13, Art.Paper, true, true);
            }
            PointF rowFrom = PointF.Empty, rowTo = PointF.Empty;
            int movingGroup = 0;
            foreach (Unit unit in selected)
            {
                if (unit.Job == Job.Idle) continue;
                if (unit.Job == Job.Move || unit.Job == Job.Attack || unit.Job == Job.AttackMove)
                {
                    movingGroup++;
                    rowFrom = Battle.Plus(rowFrom, unit.Pos.X, unit.Pos.Y);
                    rowTo = Battle.Plus(rowTo, unit.TargetPoint.X, unit.TargetPoint.Y);
                    continue;
                }
                var repairSite = unit.Job == Job.Repair ? unit.Target as Building : null;
                PointF target = repairSite == null ? unit.TargetPoint : repairSite.Pos;
                using (var pen = new Pen(Art.A(110, Art.Jade), 1.2f) { DashPattern = new[] { 3f, 5f } }) g.DrawLine(pen, unit.Pos, target);
                Art.Ring(g, Art.A(170, Art.Jade), 1, target.X - 7, target.Y - 4, 14, 8);
            }
            if (movingGroup > 0)
            {
                rowFrom = new PointF(rowFrom.X / movingGroup, rowFrom.Y / movingGroup);
                rowTo = new PointF(rowTo.X / movingGroup, rowTo.Y / movingGroup);
                bool attack = selected.Exists(u => u.Job == Job.Attack || u.Job == Job.AttackMove);
                Color routeColor = activeSquad >= 0 ? Art.SquadColor(activeSquad) : attack ? Art.Amber : Art.Jade;
                using (var pen = new Pen(Art.A(162, routeColor), 1.4f) { DashPattern = new[] { 3f, 5f } }) g.DrawLine(pen, rowFrom, rowTo);
                Art.Ring(g, Art.A(186, routeColor), 1.2f, rowTo.X - 9, rowTo.Y - 5, 18, 10);
                if (activeSquad >= 0 && movingGroup > 1)
                    foreach (Unit member in selected)
                    {
                        if (member.Job != Job.Move && member.Job != Job.AttackMove) continue;
                        PointF slot = member.TargetPoint;
                        Color roleColor = Battle.IsSoldier(member.Role) ? member.Ranged ? Art.Jade : Art.Amber : Art.Paper;
                        Art.Ring(g, Art.A(184, roleColor), 1.2f, slot.X - 6, slot.Y - 3, 12, 6);
                    }
            }
            if (selectedBuilding != null)
            {
                float r = selectedBuilding.Radius + 8;
                PointF p = selectedBuilding.Pos;
                Art.Ring(g, Art.Jade, 1.6f, p.X - r, p.Y - r * .6f, r * 2, r * 1.2f);
                if (selectedBuilding.Type == BuildingType.Tower || selectedBuilding.Type == BuildingType.Pulse)
                {
                    float range = selectedBuilding.Type == BuildingType.Pulse ? 224 : 197;
                    Art.Ring(g, Art.A(130, Art.Jade), 1.1f, p.X - range, p.Y - range, range * 2, range * 2);
                }
                if (selectedBuilding.Rally.HasValue)
                    using (var line = new Pen(Art.A(188, Art.Jade), 1.5f) { DashPattern = new[] { 4f, 4f } }) g.DrawLine(line, p, selectedBuilding.Rally.Value);
            }
            mapObjects.Clear();
            foreach (Deposit d in battle.Deposits) if (visible.Contains(d.Pos)) mapObjects.Add(d);
            foreach (Building b in battle.Buildings) if (visible.Contains(b.Pos)) mapObjects.Add(b);
            foreach (Unit u in battle.Units) if (!u.Dead && u.Carrier == null && u.InClinic == null && visible.Contains(u.Pos)) mapObjects.Add(u);
            mapObjects.Sort((a, b) => HeightKey(a).CompareTo(HeightKey(b)));
            if (battle.Arena != null)
                foreach (Unit unit in battle.Units)
                    if (unit.Active && visible.Contains(unit.Pos))
                    {
                        PointF mark = DisplayPosition(unit);
                        Art.Ring(g, SideColor(unit.Side), 1.6f, mark.X - 11, mark.Y - 4, 22, 8);
                    }
            var spriteState = g.Save();
            g.ResetTransform();
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            sprites.Prepare(renderScale * zoom);
            foreach (Equipment item in battle.GroundEquipment)
                if (visible.Contains(item.Pos)) sprites.Draw(g, item, SpritePosition(item.Pos));
            foreach (object item in mapObjects)
            {
                var d = item as Deposit;
                var b = item as Building;
                var u = item as Unit;
                if (d != null) sprites.Draw(g, d, SpritePosition(d.Pos));
                if (b != null) sprites.Draw(g, b, SpritePosition(b.Pos));
                if (u != null) sprites.Draw(g, u, SpritePosition(DisplayPosition(u)), selected.Contains(u), viewTime);
            }
            foreach (Unit unit in battle.Units)
            {
                if (unit.Enemy || !unit.Active || !visible.Contains(unit.Pos)) continue;
                int team = SquadOf(unit);
                if (team < 0) continue;
                PointF badge = Battle.Plus(DisplayPosition(unit), 18, -42);
                sprites.DrawSquadBadge(g, SpritePosition(badge), team, team == activeSquad);
            }
            g.Restore(spriteState);
            foreach (Deposit d in battle.Deposits)
            {
                if (!visible.Contains(d.Pos)) continue;
                bool high = d.Type == Resource.Wood;
                float tagY = d.Pos.Y + (high ? 26 : 31);
                DrawMapTag(g, d.Pos.X, tagY, NodeStatus(d), d.CanRenew && d.NeedsReplant ? Art.Jade : d.Stock == 0 ? Art.Muted : ResourceColors[(int)d.Type], ResourceIcons[(int)d.Type], d == selectedDeposit);
                if (d.Regeneration != Renewal.None) DrawBar(g, d.Pos.X - 23, tagY + 21, 46, 3, d.RenewalProgress, Art.Jade);
            }
            foreach (Building b in battle.Buildings)
            {
                if (!b.Alive || !visible.Contains(b.Pos)) continue;
                Art.BuildingSmoke(g, b, viewTime);
                if (b.Enemy || b.Type == BuildingType.Hall || b.Type == BuildingType.Clinic || b.Type == BuildingType.Barracks)
                {
                    int patients = b.Type == BuildingType.Clinic ? battle.Units.FindAll(u => u.InClinic == b).Count : 0;
                    string name = battle.Arena != null && b.Type == BuildingType.Hall ? battle.ArenaFactionName(b.Side) + "指挥所" :
                        b.Enemy && !battle.AreHostile(0, b.Side) ? "盟友" + Battle.BuildingName(b.Type) : Battle.BuildingName(b);
                    Color mark = battle.Arena != null || b.Enemy ? SideColor(b.Side) : b.Type == BuildingType.Clinic ? Art.Jade : Art.Amber;
                    DrawMapTag(g, b.Pos.X, b.Pos.Y + 23, name + (patients > 0 ? "  " + patients : ""), mark, BuildingIcon(b.Type), b == selectedBuilding);
                }
                if (Battle.IsProducer(b.Type) && b.Ready)
                {
                    DrawMapTag(g, b.Pos.X, b.Pos.Y + 26, CropStatus(b), b.Crop == CropStage.Ripe ? Art.Amber : Art.Jade, BuildingIcon(b.Type), b == selectedBuilding);
                    if (b.Crop != CropStage.Ripe && b.CropProgress > 0)
                        DrawBar(g, b.Pos.X - 23, b.Pos.Y + 21, 46, 3, b.CropProgress, Art.Jade);
                }
                if (!b.Ready || b.Hp < b.MaxHp * .93f || b == selectedBuilding)
                {
                    float y = b.Pos.Y - (b.Ready ? Art.BuildingHeight(b.Type) : 34) - 6;
                    DrawBar(g, b.Pos.X - 22, y, 44, 4, b.Ready ? b.Hp / (float)b.MaxHp : b.Progress, b.Ready ? SideColor(b.Side) : Art.Amber);
                }
            }
            foreach (Building b in battle.Buildings)
                if (b.Alive && b.Rally.HasValue && visible.Contains(b.Rally.Value)) DrawRally(g, b.Rally.Value);
            foreach (Unit u in battle.Units)
            {
                if (u.InClinic != null || u.Carrier != null || u.Dead || !visible.Contains(u.Pos)) continue;
                PointF p = DisplayPosition(u);
                if (u.Down)
                {
                    float y = p.Y - 12 - (float)Math.Sin(viewTime * 4) * 2;
                    DrawMapTag(g, p.X, y - 19, "待救 · " + (int)Math.Ceiling(u.Bleed) + "秒", Art.Jade, "plus", true);
                    Art.Poly(g, Art.Jade, p.X - 4, y - 2, p.X + 4, y - 2, p.X, y + 3);
                }
                else if (u.Passenger != null) DrawMapTag(g, p.X, p.Y - 56, "搬运伤员", Art.Jade, "plus", false);
                else if (selected.Contains(u) || inspected == u || u.Hp < u.MaxHp) DrawBar(g, p.X - 11, p.Y - (u.Role == Role.Brute ? 44 : 37), 22, 3, u.Hp / (float)u.MaxHp, SideColor(u.Side));
            }
            DrawEffects(g, visible);
            if (plan.HasValue && Map.Contains(mouse)) DrawPlacement(g);
            g.Restore(state);
            state = g.Save();
            g.SetClip(Map, CombineMode.Intersect);
            DrawLaneMarkers(g);
            DrawHoldMarkers(g, false);
            g.Restore(state);
            if (dragging && dragMoved)
            {
                RectangleF rect = RectangleF.Intersect(DragRect(), Map);
                if (rect.Width > 0 && rect.Height > 0)
                {
                    Art.Rect(g, Art.A(34, Art.Jade), rect.X, rect.Y, rect.Width, rect.Height);
                    Art.Border(g, Art.Jade, rect.X, rect.Y, rect.Width, rect.Height);
                }
            }
            Art.Border(g, Art.C(0x64705a), MapX, MapY, MapWidth, MapHeight);
            for (int i = 0; i < 4; i++)
            {
                float x = MapX + (i % 2) * MapWidth, y = MapY + (i / 2) * MapHeight;
                Art.Line(g, Art.Amber, 1.5f, x, y, x + (i % 2 == 0 ? 12 : -12), y);
                Art.Line(g, Art.Amber, 1.5f, x, y, x, y + (i / 2 == 0 ? 12 : -12));
            }
            Art.Plaque(g, 38, 114, 172, 28, Art.A(226, Art.Ink), Art.A(160, Art.Edge));
            Art.Icon(g, "flag", 45, 119, 18, Art.Amber);
            Label(g, battle.Field.Classic ? "青溪河谷" : battle.Field.Name, 72, 120, 13, Art.Paper, true);
            Label(g, (int)Math.Round(zoom * 100) + "%", 161, 120, 12, Art.Muted);
            if (battle.NoticeTime > 0 && !Finished)
            {
                float w = Measure(g, battle.Notice, 16, true) + 56;
                float x = MapX + (MapWidth - w) / 2;
                Art.Plaque(g, x, 115, w, 40, Art.A(238, Art.Ink), Art.Amber);
                CenterText(g, battle.Notice, x + w / 2, 125, 16, Art.Paper, true);
            }
        }

        void DrawRally(Graphics g, PointF p)
        {
            Art.Oval(g, Art.A(52, Art.Jade), p.X - 12, p.Y - 5, 24, 10);
            Art.Ring(g, Art.Jade, 1.45f, p.X - 12, p.Y - 5, 24, 10);
            Art.Icon(g, "flag", p.X - 6, p.Y - 25, 23, Art.Jade);
        }

        PointF DisplayPosition(Unit u)
        {
            return new PointF(u.PreviousPos.X + (u.Pos.X - u.PreviousPos.X) * motionBlend, u.PreviousPos.Y + (u.Pos.Y - u.PreviousPos.Y) * motionBlend);
        }

        PointF SpritePosition(PointF world)
        {
            PointF p = ScreenPoint(world);
            return new PointF(renderOrigin.X + p.X * renderScale, renderOrigin.Y + p.Y * renderScale);
        }

        void DrawMapTag(Graphics g, float center, float y, string text, Color color, string icon, bool accent)
        {
            float width = Measure(g, text, 11, true) + 25, x = center - width / 2;
            Art.Plaque(g, x, y, width, 19, Art.A(226, Art.Ink), accent ? Art.A(190, color) : Art.A(152, Art.Edge));
            Art.Icon(g, icon, x + 4, y + 3, 12, color);
            Label(g, text, x + 19, y + 2, 11, color, true);
        }

        void DrawLaneMarkers(Graphics g)
        {
            if (battle.Arena != null) return;
            if (battle.IsSkirmish) { DrawRivalMarker(g); return; }
            int lane = battle.Phase == Phase.Ready ? battle.NextEntrance : battle.ActiveEntrance;
            int wave = battle.Phase == Phase.Ready ? battle.Wave + 1 : battle.Wave;
            Battlefield field = battle.Field;
            for (int i = 0; i < field.Entrances.Length; i++)
            {
                PointF spot = ScreenPoint(field.Entrances[i]);
                bool active = i == lane || i == battle.RaidEntrance(wave, 2);
                Color color = active ? battle.Phase == Phase.Raid ? Art.Red : Art.Amber : Art.Muted;
                bool onScreen = Map.Contains(spot);
                if (!onScreen && !active) continue;
                if (onScreen)
                {
                    float x = Math.Max(Map.Left + 63, Math.Min(Map.Right - 63, spot.X + (i == 1 ? 62 : -49)));
                    float y = Math.Max(Map.Top + 10, Math.Min(Map.Bottom - 29, spot.Y - (i == 1 ? 4 : 35)));
                    DrawMapTag(g, x, y, field.EntranceNames[i], color, "flag", active);
                    if (!active) continue;
                    float radius = 8 + (float)Math.Sin(viewTime * 4) * 2;
                    Art.Ring(g, Art.A(195, color), 1.6f, spot.X - radius, spot.Y - radius, 2 * radius, 2 * radius);
                    Art.Oval(g, color, spot.X - 3, spot.Y - 3, 6, 6);
                    continue;
                }
                float edgeX = Math.Max(Map.Left + 71, Math.Min(Map.Right - 71, spot.X));
                float edgeY = Math.Max(Map.Top + 12, Math.Min(Map.Bottom - 29, spot.Y - 19));
                string arrow = spot.X > Map.Right ? " →" : spot.X < Map.Left ? " ←" : spot.Y > Map.Bottom ? " ↓" : " ↑";
                DrawMapTag(g, edgeX, edgeY, field.EntranceNames[i] + arrow, color, "flag", true);
            }
        }

        void DrawEffects(Graphics g, RectangleF visible)
        {
            foreach (Effect effect in battle.Effects)
            {
                if (effect.Life > effect.Duration || (!visible.Contains(effect.From) && !visible.Contains(effect.To))) continue;
                float f = 1 - effect.Life / effect.Duration;
                Color color = effect.Enemy ? Art.Red : Art.Amber;
                float x = effect.To.X, y = effect.To.Y;
                int alpha = (int)(245 * (1 - f));
                switch (effect.Kind)
                {
                    case EffectKind.Pulse:
                        Color pulse = effect.Enemy ? Art.Red : Art.C(0xa1dfff);
                        Art.Line(g, Art.A(alpha / 2, pulse), 7, effect.From.X, effect.From.Y, x, y);
                        Art.Line(g, Art.A(alpha, Art.Paper), 2, effect.From.X, effect.From.Y, x, y);
                        break;
                    case EffectKind.Arrow:
                        float front = Math.Min(1, f * 1.21f);
                        PointF tip = ArrowPoint(effect, front), shaft = ArrowPoint(effect, Math.Max(0, front - .18f)), trail = ArrowPoint(effect, Math.Max(0, front - .48f));
                        Art.Line(g, Art.A(125, color), 3.6f, trail.X, trail.Y, tip.X, tip.Y);
                        Art.Line(g, Art.Paper, 1.65f, shaft.X, shaft.Y, tip.X, tip.Y);
                        Art.Oval(g, color, tip.X - 2f, tip.Y - 2f, 4, 4);
                        break;
                    case EffectKind.Slash:
                        float turn = (float)(Math.Atan2(y - effect.From.Y, x - effect.From.X) * 180 / Math.PI);
                        float span = 31 + f * 24, pivotX = (effect.From.X + x) / 2, pivotY = (effect.From.Y + y) / 2;
                        using (var pen = new Pen(Art.A(alpha / 2, color), 6)) g.DrawArc(pen, pivotX - span / 2, pivotY - span / 2, span, span, turn - 86, 117);
                        using (var pen = new Pen(Art.A(alpha, Art.Paper), 2.4f)) g.DrawArc(pen, pivotX - span / 2, pivotY - span / 2, span, span, turn - 71, 104);
                        break;
                    case EffectKind.Sparks:
                        if (f < .42f) Art.Oval(g, Art.A((int)(145 * (1 - f / .42f)), Art.Paper), x - 4, y - 4, 8, 8);
                        using (var spark = new Pen(Art.A(alpha, color), 1.7f)) for (int i = 0; i < 5; i++)
                        {
                            double angle = i * 1.257 + x * .011;
                            float dx = (float)Math.Cos(angle), dy = (float)Math.Sin(angle) * .75f;
                            float distance = 4 + f * (13 + i * 3);
                            g.DrawLine(spark, x + dx * (distance - 4), y + dy * (distance - 4), x + dx * distance, y + dy * distance);
                        }
                        break;
                    case EffectKind.Dust:
                        for (int i = -1; i <= 1; i++)
                        {
                            float size = 5 + f * 13;
                            Art.Oval(g, Art.A(alpha / 3, Art.C(0xd4bb84)), x - size / 2 + i * (5 + f * 12), y - 2 - f * (8 + (i + 1) * 3), size, size * .73f);
                        }
                        break;
                    case EffectKind.MoveOrder:
                    case EffectKind.AttackOrder:
                        float radius = 8 + f * (effect.Kind == EffectKind.AttackOrder ? 22 : 12);
                        Color mark = Art.A(alpha, effect.Kind == EffectKind.AttackOrder ? Art.Amber : Art.Jade);
                        Art.Ring(g, mark, 1.7f, x - radius, y - radius * .6f, 2 * radius, 1.2f * radius);
                        if (effect.Kind == EffectKind.AttackOrder) Art.Icon(g, "swords", x - 9, y - 27 - f * 5, 18, mark);
                        break;
                    case EffectKind.Text:
                        CenterText(g, effect.Caption, x, y - 41 - f * 28, 14, Art.A((int)(255 * (1 - f * .8f)), Art.Amber), true);
                        break;
                    case EffectKind.Heal:
                        float expand = 9 + f * 12;
                        Art.Ring(g, Art.A(alpha, Art.Jade), 1.55f, x - expand, y + 8 - expand * .45f, expand * 2, expand * .9f);
                        if (string.IsNullOrEmpty(effect.Caption))
                            Art.Icon(g, "plus", x - 8, y - 12 - f * 15, 16, Art.A(alpha, Art.Jade));
                        else
                        {
                            Art.Line(g, Art.A(alpha / 2, Art.Jade), 2, effect.From.X, effect.From.Y, x, y);
                            CenterText(g, effect.Caption, x, y - 33 - f * 24, 16, Art.A(alpha, Art.Jade), true);
                        }
                        break;
                    case EffectKind.Repair:
                        Color repaired = Art.A(alpha, Art.C(0xffd48a));
                        Art.Icon(g, "repair", x - 7, y - 14 - f * 15, 14, repaired);
                        CenterText(g, effect.Caption, x, y - 29 - f * 15, 14, repaired, true);
                        break;
                }
            }
        }

        static PointF ArrowPoint(Effect effect, float progress)
        {
            return new PointF(effect.From.X + (effect.To.X - effect.From.X) * progress,
                effect.From.Y + (effect.To.Y - effect.From.Y) * progress - (float)Math.Sin(progress * Math.PI) * 14);
        }

        void DrawPlacement(Graphics g)
        {
            PointF p = Battle.Snap(World(mouse));
            BuildingType type = plan.Value;
            string error = battle.PlacementError(type, p);
            Color color = error == null ? Art.Jade : Art.Red;
            int x0 = Math.Max(0, (int)p.X / Battle.Cell - 3), y0 = Math.Max(0, (int)p.Y / Battle.Cell - 3);
            for (int x = x0; x < Math.Min(x0 + 7, battle.Field.Width / Battle.Cell); x++)
                for (int y = y0; y < Math.Min(y0 + 7, battle.Field.Height / Battle.Cell); y++)
                Art.Border(g, Art.A(32, Art.Paper), x * 32, y * 32, 32, 32);
            if (type == BuildingType.Tower) Art.Ring(g, Art.A(118, color), 1.15f, p.X - 197, p.Y - 197, 394, 394);
            float r = Battle.Radius(type) + 6;
            Art.Oval(g, Art.A(70, color), p.X - r, p.Y - r * .65f, r * 2, r * 1.3f);
            Art.Ring(g, color, 1.5f, p.X - r, p.Y - r * .65f, r * 2, r * 1.3f);
            var ghost = new Building { Type = type, Pos = p, Radius = Battle.Radius(type), Hp = 1, Progress = 1 };
            Art.BuildingSprite(g, ghost);
            DrawMapTag(g, p.X, p.Y + 27, error ?? "左键部署 · 右键退出放置", color, BuildingIcon(type), true);
        }

        static float HeightKey(object obj)
        {
            var unit = obj as Unit; if (unit != null) return unit.Pos.Y;
            var building = obj as Building; if (building != null) return building.Pos.Y;
            return ((Deposit)obj).Pos.Y;
        }

        void DrawBrief(Graphics g)
        {
            Art.Plaque(g, 1130, 100, 286, 766, Art.Panel, Art.Edge);
            Label(g, "雷达", 1150, 113, 19, Art.Paper, true, true);
            Art.Oval(g, Art.Jade, 1284, 123, 5, 5); Label(g, "友军", 1296, 115, 11, Art.Muted);
            Art.Oval(g, Art.Red, 1344, 123, 5, 5); Label(g, "敌军", 1356, 115, 11, Art.Muted);
            Art.Line(g, Art.Edge, 1, 1149, 552, 1397, 552);
            if (battle.Arena != null) { DrawArenaBrief(g); return; }
            if (battle.IsSkirmish) { DrawSkirmishBrief(g); return; }
            Label(g, "第 " + (battle.StageIndex + 1) + " 关 · " + battle.Field.Name, 1150, 569, 16, Art.Paper, true, true);
            Label(g, "守住议事堂", 1325, 573, 12, Art.Muted);
            Art.Rect(g, Art.C(0x12221e), 1149, 598, 248, 55);
            Art.Border(g, Art.Edge, 1149, 598, 248, 55);
            bool prepare = battle.Phase == Phase.Ready;
            int wave = prepare ? battle.Wave + 1 : battle.Wave;
            Art.Icon(g, prepare ? "flag" : "swords", 1160, 608, 24, prepare ? Art.Amber : Art.Red);
            Label(g, "第 " + wave + " 波" + (prepare ? "  ·  备战" : "  ·  来袭"), 1194, 604, 16, Art.Paper, true);
            int lane = prepare ? battle.NextEntrance : battle.ActiveEntrance;
            string[] names = battle.Field.EntranceNames;
            Label(g, names[lane] + (battle.SplitAttack(wave) ? " / " + names[battle.RaidEntrance(wave, 2)] : ""), 1194, 627, 11, Art.Muted);
            string count = prepare ? Timestamp(Math.Max(0, (int)Math.Ceiling(battle.Countdown))) : "余 " + battle.Enemies;
            Label(g, count, 1385 - Measure(g, count, 17, true), 605, 17, prepare ? Art.Amber : Art.Red, true);
            for (int i = 0; i < battle.StageWaves; i++)
            {
                Color c = i + 1 < wave ? Art.Jade : i + 1 == wave ? prepare ? Art.Amber : Art.Red : Art.Edge;
                Art.Rect(g, c, 1161 + 28 * i, 647, 24, 2);
            }
            if (prepare) Button(g, Early, "提前迎敌   ›", false);
            else
            {
                Art.Plaque(g, Early.X, Early.Y, Early.Width, Early.Height, Art.C(0x2d2e26), Art.C(0x554b3e));
                CenterText(g, "敌军正在进攻", 1273, 669, 14, Art.Red, true);
            }
            Art.Line(g, Art.Edge, 1, 1150, 709, 1397, 709);
            if (WaveSevenInView) { DrawWaveSevenBrief(g); return; }
            if (!battle.Field.Classic)
            {
                Label(g, battle.Field.HasRiver ? "扼守北桥和南桥" : "守住两处山口", 1152, 724, 14, Art.Paper, true);
                Label(g, battle.Field.HasRiver ? "河东储量较多，可设仓库缩短运送。" : "岩脊不可通行，工事可封锁谷道。", 1152, 754, 12, Art.Muted);
                Label(g, "雷达上的金色菱形标出通道。", 1152, 784, 12, Art.Amber);
                return;
            }
            Objective(g, 721, "采集并运回资源", battle.Gathered >= 12, battle.Gathered + " / 12");
            Objective(g, 756, "完工一座建筑", battle.Built >= 1, battle.Built + " / 1");
            Objective(g, 791, "救治一名伤员", battle.Recovered >= 1, battle.Recovered + " / 1");
        }

        void DrawOverview(Graphics g)
        {
            Rectangle mapScreen = DeviceRect(Minimap);
            ResizeRaster(ref mapPixels, mapScreen.Size, raster =>
            {
                raster.DrawImage(terrain, new Rectangle(Point.Empty, mapScreen.Size));
                Art.Rect(raster, Art.A(102, Art.Ink), 0, 0, mapScreen.Width, mapScreen.Height);
            });
            DrawRaster(g, mapPixels, mapScreen, Point.Empty);
            foreach (Building b in battle.Buildings)
                if (b.Alive)
                {
                    PointF p = OverviewPoint(b.Pos);
                    Color mark = battle.Arena != null || b.Enemy ? SideColor(b.Side) : b.Type == BuildingType.Hall ? Art.Amber : Art.C(0xc9b285);
                    Art.Rect(g, mark, p.X - 2, p.Y - 2, 4, 4);
                    if ((battle.Arena != null || b.Enemy) && b.Type == BuildingType.Hall) Art.Ring(g, mark, 1.3f, p.X - 6, p.Y - 6, 12, 12);
                    if (b.Rally.HasValue)
                    {
                        PointF rally = OverviewPoint(b.Rally.Value);
                        Art.Poly(g, Art.Jade, rally.X, rally.Y - 4, rally.X + 4, rally.Y, rally.X, rally.Y + 4, rally.X - 4, rally.Y);
                    }
                }
            foreach (Unit u in battle.Units)
                if (u.Active)
                {
                    PointF p = OverviewPoint(u.Pos);
                    Art.Oval(g, SideColor(u.Side), p.X - 1.5f, p.Y - 1.5f, 3, 3);
                }
            for (int i = 0; i < battle.Field.PassCount; i++)
            {
                PointF p = OverviewPoint(battle.Field.PassPoint(i));
                Art.Poly(g, Art.Amber, p.X, p.Y - 4, p.X + 4, p.Y, p.X, p.Y + 4, p.X - 4, p.Y);
            }
            PointF cameraMarker = OverviewPoint(camera);
            float cameraWidth = Minimap.Width * CameraWidth / battle.Field.Width, cameraHeight = Minimap.Height * CameraHeight / battle.Field.Height;
            Art.Rect(g, Art.A(27, Art.Paper), cameraMarker.X, cameraMarker.Y, cameraWidth, cameraHeight);
            Art.Border(g, Art.A(220, Art.Paper), cameraMarker.X, cameraMarker.Y, cameraWidth, cameraHeight);
            DrawHoldMarkers(g, true);
            if (WaveSevenInView) DrawWaveSevenRadar(g);
            Art.Border(g, Art.Edge, Minimap.X - 1, Minimap.Y - 1, Minimap.Width + 2, Minimap.Height + 2);
        }

        PointF OverviewPoint(PointF world)
        {
            return new PointF(Minimap.X + world.X / battle.Field.Width * Minimap.Width, Minimap.Y + world.Y / battle.Field.Height * Minimap.Height);
        }

        void Objective(Graphics g, int y, string label, bool done, string status)
        {
            Art.Rect(g, done ? Art.C(0x2b5145) : Art.C(0x243832), 1152, y + 5, 18, 18);
            Art.Border(g, done ? Art.C(0x619980) : Art.C(0x597064), 1152, y + 5, 18, 18);
            if (done) Art.Icon(g, "check", 1154, y + 7, 14, Art.Jade);
            Label(g, label, 1184, y + 3, 14, done ? Art.Jade : Art.Paper);
            Label(g, status, 1395 - Measure(g, status, 12), y + 7, 12, Art.Muted);
        }

        static string BuildingIcon(BuildingType type)
        {
            switch (type)
            {
                case BuildingType.Hall: return "hall";
                case BuildingType.Clinic: return "clinic";
                case BuildingType.Tower: return "tower";
                case BuildingType.Barracks: return "camp";
                case BuildingType.Farm: return "farm";
                case BuildingType.Grove: return "wood";
                case BuildingType.Quarry: return "stone";
                case BuildingType.Pulse: return "pulse";
                case BuildingType.Warehouse: return "warehouse";
                case BuildingType.House: return "house";
                default: return "wall";
            }
        }
        static string RoleIcon(Role role)
        {
            switch (role)
            {
                case Role.Worker: return "worker";
                case Role.Medic: return "medic";
                case Role.Engineer: return "repair";
                case Role.Siege: return "pulse";
                case Role.Archer:
                case Role.Skirmisher: return "archer";
                case Role.Pikeman: return "pike";
                case Role.Crossbowman: return "crossbow";
                default: return "guard";
            }
        }
        static RectangleF TabBox(int i) { return new RectangleF(1150 + i * 83, 283, 80, 31); }
        static RectangleF PlanBox(int i) { return new RectangleF(1150 + (i % 2) * 127, 325 + (i / 2) * 34, 119, 32); }
        static RectangleF RecruitBox(int i) { return new RectangleF(1150 + (i % 2) * 127, 325 + (i / 2) * 37, 119, 34); }
        static RectangleF TrainingTabBox(BuildingType type) { return new RectangleF(type == BuildingType.Clinic ? 1300 : 1252, 475, 44, 16); }
        static RectangleF TrainingBox(int i) { return new RectangleF(1150 + i * 50, 493, 46, 29); }
        static RectangleF CancelBox(int i)
        {
            RectangleF slot = TrainingBox(i);
            return new RectangleF(slot.Right - 17, slot.Y, 17, 18);
        }

        static int QueueSlotAt(PointF p)
        {
            for (int i = 0; i < Battle.TrainingLimit; i++) if (TrainingBox(i).Contains(p)) return i;
            return -1;
        }
        static RectangleF TechBox(int i) { return new RectangleF(1150, 390 + i * 42, 246, 39); }
        static RectangleF SquadBox(int i) { return new RectangleF(82 + i * 21, 766, 18, 18); }
        bool BuildingReady(BuildingType type) { return battle.Buildings.Exists(b => !b.Enemy && b.Type == type && b.Alive && b.Ready); }

        Building CurrentTrainingBuilding(BuildingType type)
        {
            if (selectedBuilding != null && !selectedBuilding.Enemy && selectedBuilding.Type == type && selectedBuilding.Alive) return selectedBuilding;
            Building focused = type == BuildingType.Clinic ? focusedClinic : focusedBarracks;
            return focused != null && focused.Alive ? focused : battle.DefaultTrainingBuilding(type);
        }

        void FocusTrainingBuilding(Building building)
        {
            trainingQueueType = building.Type;
            if (building.Type == BuildingType.Clinic) focusedClinic = building;
            else focusedBarracks = building;
        }

        static string CropStatus(Building field)
        {
            if (!Battle.IsProducer(field.Type) || !field.Ready) return "";
            string name = Battle.BuildingName(field.Type) + " · ";
            if (field.Type == BuildingType.Quarry) return name + (field.Ore == null || field.Ore.Stock == 0 ? "矿藏耗尽" : "矿藏 " + field.Ore.Stock);
            if (field.Crop == CropStage.Ripe) return name + "可收获 " + field.HarvestRemaining;
            if (field.Crop == CropStage.Growing) return name + "生长中";
            return name + (field.CropProgress > 0 ? "补种中" : "待种植");
        }

        void DrawCommands(Graphics g)
        {
            Art.Plaque(g, 24, 757, 1088, 109, Art.Panel, Art.Edge);
            Art.Line(g, Art.Edge, 1, 312, 768, 312, 854);
            Art.Line(g, Art.Edge, 1, 752, 768, 752, 854);
            Label(g, "编队", 40, 767, 12, Art.Muted);
            for (int i = 0; i < squads.Length; i++)
            {
                RectangleF box = SquadBox(i);
                bool assigned = squads[i] != null && squads[i].Exists(u => !u.Dead);
                Color mark = assigned ? Art.SquadColor(i) : Art.Edge;
                Color fill = i == activeSquad ? mark : box.Contains(mouse) ? Art.PanelLight : Art.Ink;
                Art.Rect(g, fill, box.X, box.Y, box.Width, box.Height);
                Art.Border(g, mark, box.X, box.Y, box.Width, box.Height);
                CenterText(g, ((i + 1) % 10).ToString(), box.X + 9, box.Y + 1, 11, i == activeSquad ? Art.Ink : assigned ? mark : Art.Muted, assigned);
            }
            Label(g, "战况记录", 337, 768, 15, Art.Paper, true, true);
            for (int i = 0; i < Math.Min(3, battle.Log.Count); i++)
            {
                Art.Oval(g, i == 0 ? Art.Amber : Art.Edge, 339, 798 + i * 19, 4, 4);
                Label(g, battle.Log[i], 352, 792 + i * 19, 12, i == 0 ? Art.Paper : Art.Muted);
            }
            if (!DrawWorkerModes(g))
            {
                Label(g, "村庄进展", 776, 768, 15, Art.Paper, true, true);
                Art.Icon(g, "food", 777, 796, 17, Art.Amber);
                Label(g, "农田入库  " + battle.FarmFood, 804, 795, 13, Art.Paper);
                int researched = 0;
                foreach (Tech tech in Technologies) if (battle.HasTech(tech)) researched++;
                string research = battle.Researching.HasValue ? "研究中  " + Battle.TechName(battle.Researching.Value) + "  " + (int)(100 * battle.ResearchProgress) + "%" : Battle.EraName(battle.Age) + " · 科技 " + researched + " / " + Technologies.Length;
                Art.Icon(g, "swords", 777, 824, 17, Art.Jade);
                Label(g, research, 804, 822, 13, Art.Paper);
            }
            if (selected.Count > 1) DrawRoleFilters(g);
            else if (selected.Count == 1)
            {
                string icon = RoleIcon(selected[0].Role);
                Unit one = selected[0];
                string text = Battle.RoleName(one.Role) + (one.Role == Role.Worker ? "" : "  Lv." + one.Level);
                string detail = JobName(one) + "  ·  " + one.Hp + " / " + one.MaxHp;
                if (one.Role == Role.Worker && one.Cargo > 0 && battle.Bank[(int)one.CargoType] >= battle.StorageLimit)
                    detail = "库存已满 · 携带 " + one.Cargo + " " + Battle.ResourceName(one.CargoType);
                DrawSelection(g, icon, text, detail, Art.Jade);
                if (one.Role != Role.Worker)
                {
                    string gear = (one.Weapon == null ? "" : one.Weapon.Name) + (one.Armor == null ? "" : (one.Weapon == null ? "" : " · ") + one.Armor.Name);
                    string experience = one.Level == Battle.MaxLevel ? "已满级" : "经验 " + one.Experience + "/" + Battle.ExperienceForNext(one);
                    Label(g, gear.Length == 0 ? experience : gear + " · " + experience, 107, 844, 10, Art.Amber);
                }
            }
            else if (selectedBuilding != null)
            {
                Building b = selectedBuilding;
                int patients = battle.Units.FindAll(u => u.InClinic == b).Count;
                string detail = !b.Ready ? "施工进度  " + (int)(100 * b.Progress) + "%" : "耐久  " + b.Hp + " / " + b.MaxHp + (patients > 0 ? "  ·  治疗中 " + patients : "");
                if (b.Ready && b.SupportsRally)
                {
                    string rally = b.Rally.HasValue ? "集结点已设定 · 右键更新" : "右键战场或雷达设置集结点";
                    if (b.Type == BuildingType.Clinic) Label(g, rally, 107, 844, 10, Art.Jade);
                    else detail = rally;
                }
                if (b.Ready && Battle.IsProducer(b.Type)) detail = CropStatus(b) + " · 村民右键生产";
                if (b.Type == BuildingType.Warehouse) detail += "  ·  各资源库存 +" + Battle.WarehouseStorage;
                if (b.Type == BuildingType.House) detail += "  ·  人口上限 +" + Battle.HousePopulation;
                if (b.Type == BuildingType.Hall && !b.Enemy) detail = "耐久 " + b.Hp + " / " + b.MaxHp + "  ·  T 科技";
                bool ally = b.Enemy && !battle.AreHostile(0, b.Side);
                DrawSelection(g, BuildingIcon(b.Type), ally ? "盟友 · " + Battle.BuildingName(b.Type) : Battle.BuildingName(b),
                    detail, b.Enemy ? SideColor(b.Side) : Art.Amber);
            }
            else if (selectedDeposit != null) DrawSelection(g, ResourceIcons[(int)selectedDeposit.Type], NodeStatus(selectedDeposit), "储量 " + selectedDeposit.Stock + (selectedDeposit.CanRenew ? " · 可补种" : " · 不可再生"), ResourceColors[(int)selectedDeposit.Type]);
            else if (inspected != null && !inspected.Dead)
            {
                string detail = inspected.InClinic != null ? "治疗中，即将返回阵线" : inspected.Carrier != null ? "正在送往医庐" : inspected.Down ? "选择己方单位后，右键救援" : "生命  " + inspected.Hp + " / " + inspected.MaxHp;
                string name = inspected.Enemy && !battle.AreHostile(0, inspected.Side) ? "盟友 · " + Battle.RoleName(inspected.Role) : Battle.RoleName(inspected.Role);
                DrawSelection(g, inspected.Down ? "plus" : RoleIcon(inspected.Role), name, detail, SideColor(inspected.Side));
            }
            else DrawSelection(g, "guard", "尚未选择单位", "左键点选或拖动鼠标框选", Art.Muted);
        }

        void DrawSidebarCommands(Graphics g)
        {
            for (int i = 0; i < TabNames.Length; i++)
            {
                RectangleF tab = TabBox(i);
                bool active = (int)commandTab == i;
                Color fill = active ? Art.C(0x3b4130) : tab.Contains(mouse) ? Art.PanelLight : Art.Ink;
                Art.Plaque(g, tab.X, tab.Y, tab.Width, tab.Height, fill, active ? Art.Amber : Art.Edge);
                CenterText(g, TabNames[i], tab.X + tab.Width / 2, tab.Y + 6, 13, active ? Art.Amber : Art.Paper, true);
            }

            if (commandTab == CommandTab.Build)
            {
                DrawConstructionCards(g);
                return;
            }
            else if (commandTab == CommandTab.Recruit)
            {
                Building barracks = CurrentTrainingBuilding(BuildingType.Barracks);
                Building clinic = CurrentTrainingBuilding(BuildingType.Clinic);
                bool space = battle.Population + battle.ReservedPopulation < battle.PopulationLimit;
                for (int i = 0; i < Recruits.Length; i++)
                {
                    Role role = Recruits[i];
                    int[] cost = Battle.Cost(role);
                    BuildingType type = Battle.RecruitAt(role);
                    Building building = type == BuildingType.Clinic ? clinic : type == BuildingType.Barracks ? barracks : null;
                    bool ready = role == Role.Worker ? BuildingReady(BuildingType.Hall) :
                        building != null && building.Ready && building.Training.Count < Battle.TrainingLimit;
                    int queued = 0;
                    if (building != null)
                        foreach (TrainingOrder item in building.Training) if (item.Role == role) queued++;
                    bool active = queued > 0 && building.Training[0].Role == role;
                    bool unlocked = battle.RoleUnlocked(role);
                    CommandCard(g, RecruitBox(i), Battle.RoleName(role), RoleIcon(role), RecruitKeys[i], cost,
                        space && ready && unlocked && battle.CanPay(cost), active);
                    if (queued > 0) Label(g, "×" + queued, RecruitBox(i).Right - 20, RecruitBox(i).Y + 19, 10, Art.Amber, true);
                    else if (!unlocked) Label(g, "工坊", RecruitBox(i).Right - 26, RecruitBox(i).Y + 19, 9, Art.Muted);
                }
                return;
            }
            else
            {
                DrawEraPanel(g);
                for (int i = 0; i < Technologies.Length; i++) TechCard(g, i);
            }
        }

        void DrawTrainingQueue(Graphics g, Building building)
        {
            Art.Line(g, Art.Edge, 1, 1150, 473, 1396, 473);
            int count = building == null ? 0 : building.Training.Count;
            int number = 0;
            if (building != null)
                foreach (Building b in battle.Buildings)
                {
                    if (!b.Enemy && b.Type == building.Type) number++;
                    if (b == building) break;
                }
            string name = Battle.BuildingName(trainingQueueType);
            Label(g, building == null ? name + "队列" : name + " " + number + " 队列", 1150, 476, 12, Art.Paper, true);
            DrawTrainingTab(g, BuildingType.Barracks);
            DrawTrainingTab(g, BuildingType.Clinic);
            string occupancy = count + " / " + Battle.TrainingLimit;
            Label(g, occupancy, 1395 - Measure(g, occupancy, 11, true), 477, 11, Art.Muted, true);
            for (int i = 0; i < Battle.TrainingLimit; i++)
            {
                RectangleF slot = TrainingBox(i);
                bool filled = i < count, current = i == 0 && filled;
                Color accent = current ? Art.Amber : filled ? Art.Jade : Art.Edge;
                Color fill = filled && slot.Contains(mouse) ? Art.C(0x385144) : current ? Art.C(0x383a2b) : Art.Ink;
                Art.Plaque(g, slot.X, slot.Y, slot.Width, slot.Height, fill, accent);
                if (filled)
                {
                    Art.Icon(g, RoleIcon(building.Training[i].Role), slot.X + 7, slot.Y + 5, 19, accent);
                    RectangleF remove = CancelBox(i);
                    Color cross = remove.Contains(mouse) ? Art.Red : Art.Muted;
                    Art.Line(g, cross, 1.3f, remove.X + 5, remove.Y + 5, remove.X + 11, remove.Y + 11);
                    Art.Line(g, cross, 1.3f, remove.X + 11, remove.Y + 5, remove.X + 5, remove.Y + 11);
                }
                else CenterText(g, "·", slot.X + 23, slot.Y + 3, 16, Art.Edge);
            }

            if (count == 0)
            {
                string hint = building == null ? "建好" + name + "后即可训练。" : !building.Ready ? "等待这座" + name + "完工。" : "单击添加 · Shift + 单击批量添加";
                Label(g, hint, 1150, 533, 11, Art.Muted);
                return;
            }

            TrainingOrder order = building.Training[0];
            DrawBar(g, 1150, 525, 246, 5, order.Progress, building.ExitBlocked ? Art.Red : Art.Amber);
            string status = building.ExitBlocked ? "已完成 · 出口拥堵" : "训练" + Battle.RoleName(order.Role) + "  " + (int)(100 * order.Progress) + "%";
            Label(g, status, 1150, 533, 11, building.ExitBlocked ? Art.Red : Art.Paper, true);
            Label(g, "右键取消", 1346, 533, 11, Art.Muted);
        }

        void DrawTrainingTab(Graphics g, BuildingType type)
        {
            RectangleF tab = TrainingTabBox(type);
            bool active = trainingQueueType == type;
            Art.Plaque(g, tab.X, tab.Y, tab.Width, tab.Height, active ? Art.C(0x3e3d2c) : tab.Contains(mouse) ? Art.PanelLight : Art.Ink, active ? Art.Amber : Art.Edge);
            CenterText(g, Battle.BuildingName(type), tab.X + tab.Width / 2, tab.Y + 1, 11, active ? Art.Amber : Art.Paper, true);
        }

        void DrawSelection(Graphics g, string icon, string main, string sub, Color color)
        {
            Art.Plaque(g, 40, 792, 53, 52, Art.C(0x243a32), Art.Edge);
            Art.Icon(g, icon, 51, 802, 31, color);
            Label(g, main, 107, 795, 18, Art.Paper, true);
            Label(g, sub, 107, 825, 11, Art.Muted);
        }

        void CommandCard(Graphics g, RectangleF rect, string name, string icon, string key, int[] cost, bool enabled, bool active)
        {
            Color mark = active ? Art.Amber : enabled ? Art.Jade : Art.Muted;
            Color fill = active ? Art.C(0x3e3d2c) : rect.Contains(mouse) ? Art.C(0x2c4339) : Art.C(0x21352f);
            Art.Plaque(g, rect.X, rect.Y, rect.Width, rect.Height, fill, active ? Art.Amber : Art.Edge);
            Art.Icon(g, icon, rect.X + 8, rect.Y + 4, 16, mark);
            Label(g, name, rect.X + 31, rect.Y + 3, 13, enabled ? Art.Paper : Art.Muted, true);
            int badgeWidth = key.Length > 1 ? 29 : 15;
            float badge = rect.Right - badgeWidth - 5;
            Art.Rect(g, Art.Ink, badge, rect.Y + 4, badgeWidth, 13);
            CenterText(g, key, badge + badgeWidth / 2f, rect.Y + 4, 9, Art.Amber, true);
            DrawCosts(g, cost, rect.X + 9, rect.Y + 19, 28);
        }

        void TechCard(Graphics g, int i)
        {
            Tech tech = Technologies[i];
            RectangleF box = TechBox(i);
            bool done = battle.HasTech(tech), active = battle.Researching == tech;
            int[] cost = Battle.Cost(tech);
            bool available = !done && !battle.Researching.HasValue && battle.CanPay(cost);
            Color color = done ? Art.Jade : active ? Art.Amber : available ? Art.Paper : Art.Muted;
            Art.Plaque(g, box.X, box.Y, box.Width, box.Height, box.Contains(mouse) ? Art.PanelLight : Art.C(0x21352f), done || active ? color : Art.Edge);
            Art.Icon(g, TechIcons[i], box.X + 12, box.Y + 9, 21, color);
            Label(g, Battle.TechName(tech), box.X + 46, box.Y + 2, 13, color, true);
            Label(g, TechDetails[i], box.X + 46, box.Y + 14, 11, Art.Muted);
            string status = done ? "已研究" : active ? "研究中 " + (int)(battle.ResearchProgress * 100) + "%" : Battle.ResearchTime(tech) + " 秒";
            Label(g, status, box.Right - Measure(g, status, 11, true) - 11, box.Y + 3, 11, color, true);
            if (active) DrawBar(g, box.X + 46, box.Bottom - 9, box.Width - 58, 4, battle.ResearchProgress, Art.Amber);
            else if (!done) DrawCosts(g, cost, box.X + 46, box.Y + 25, 40);
        }

        void DrawCosts(Graphics g, int[] cost, float x, float y, int spacing)
        {
            for (int i = 0; i < cost.Length; i++)
            {
                if (cost[i] == 0) continue;
                Color c = battle.Bank[i] >= cost[i] ? ResourceColors[i] : Art.Red;
                Art.Icon(g, ResourceIcons[i], x, y + 2, 11, c);
                Label(g, cost[i].ToString(), x + 13, y, 11, c);
                x += spacing;
            }
        }

        string CountSelection()
        {
            var parts = new List<string>();
            foreach (Role role in Recruits)
            {
                int n = selected.FindAll(u => u.Role == role).Count;
                if (n > 0) parts.Add(Battle.RoleName(role) + " " + n);
            }
            return string.Join("  ·  ", parts);
        }

        static string JobName(Unit u)
        {
            switch (u.Job)
            {
                case Job.Gather: return u.Cargo > 0 ? "运送资源" : "采集中";
                case Job.Replant: return u.Cargo > 0 ? "运送资源" : u.Target is Deposit && ((Deposit)u.Target).Regeneration == Renewal.Growing ? "等待生长" : "补种中";
                case Job.Farm: return u.Cargo > 0 ? "运送资源" : "生产中";
                case Job.Repair: return u.Moving ? "前往维修" : "维修建筑";
                case Job.Pickup: return "拾取装备";
                case Job.Move: return "移动中";
                case Job.Return: return u.ReturnSquad == null && u.SupportSquad == null ? "返回原阵线" : "返回编队";
                case Job.Rescue: return "前往救援";
                case Job.Carry: return "搬运伤员";
                case Job.Treat: return "前往医庐";
                case Job.Escort: return "跟随救护";
                case Job.SquadSupport: return u.Role == Role.Engineer ? "随队行动" : "随队治疗";
                case Job.Hold: return "守位";
                case Job.Attack: return "攻击中";
                case Job.AttackMove: return "进攻移动";
                default: return u.Role == Role.Worker || u.Role == Role.Engineer ? "待命" : u.Role == Role.Medic ? "就地救护" : "就地防守";
            }
        }

        void DrawTooltip(Graphics g)
        {
            string[] planHints = { "自动攻击射程内的敌军。随时代提高伤害。", "拦住敌军，争取时间。", "完工后部署，再排队训练部队。", "治疗伤员，也可排队训练医护兵。", "粮食可再生，派村民循环播种和收割。", "木材可再生，派村民循环育苗和砍伐。", "在有储量的石矿旁部署。矿藏开采后不会恢复。", "未来时代解锁，远程脉冲火力。",
                "各资源库存 +" + Battle.WarehouseStorage + " · 村民可就近交货", "村庄人口上限 +" + Battle.HousePopulation + " · 村民和士兵共用" };
            string[] recruitHints = {
                "村民可采集、耕种、施工和搬运伤员。",
                "刀盾兵生命较高，适合守在前排。",
                "弓手出手快，近战贴身时会短退。",
                "医庐训练 · Shift + 单击批量排队 · 随队治疗和救援",
                "长矛兵的近战距离较远，对重甲敌兵有额外伤害。",
                "工坊时代解锁。弩手射程更远，对破城机有额外伤害。",
                "兵营训练 · 右键手动维修 · 研究工程学后随队自动维修并归队"
            };
            if (commandTab == CommandTab.Build)
            {
                for (int i = 0; i < Plans.Length; i++) if (PlanBox(i).Contains(mouse)) { Hint(g, 1129, PlanBox(i).Y - 34, planHints[i]); return; }
                for (int i = 0; i < battle.Construction.Count; i++) if (ConstructionBox(i).Contains(mouse))
                {
                    ConstructionOrder order = battle.Construction[i];
                    Hint(g, 1129, 478, Battle.BuildingName(order.Type) + (order.Ready ? " · 左键放置" : " · 建造 " + (int)(order.Progress * 100) + "%") + " · 右键取消退款");
                    return;
                }
            }
            if (commandTab == CommandTab.Recruit)
            {
                for (int i = 0; i < Recruits.Length; i++) if (RecruitBox(i).Contains(mouse)) { Hint(g, 1129, RecruitBox(i).Y - 34, recruitHints[i]); return; }
                Building building = CurrentTrainingBuilding(trainingQueueType);
                int slot = QueueSlotAt(mouse);
                if (building != null && slot >= 0 && slot < building.Training.Count)
                {
                    Hint(g, 1129, TrainingBox(slot).Y - 34, "点 × 或右键取消" + Battle.RoleName(building.Training[slot].Role) + "，退回资源。");
                    return;
                }
            }
            if (commandTab == CommandTab.Research && EraBox.Contains(mouse) && battle.NextEraTech.HasValue)
            {
                Tech next = battle.NextEraTech.Value;
                string gain = next == Tech.Workshop ? "强化部队，解锁村民单项自动分工。" : next == Tech.Industry ? "加快建造训练，解锁村民自动均衡。" : "解锁脉冲塔和能量武器。";
                Hint(g, 1129, EraBox.Y - 34, Battle.ResearchTime(next) + " 秒 · " + gain);
                return;
            }
            for (int i = 0; i < squads.Length; i++) if (SquadBox(i).Contains(mouse))
            {
                int key = (i + 1) % 10;
                string description = squads[i] == null ? "Ctrl + " + key + " 保存当前编队" : "编队 " + key + " · " + squads[i].FindAll(unit => unit.Active).Count + " 名可行动 · 点击召回，双按数字定位";
                Hint(g, SquadBox(i).X, 717, description);
                return;
            }
            if (DrawControlTooltip(g)) return;
            if (Early.Contains(mouse) && battle.Phase == Phase.Ready) Hint(g, 1110, Early.Y - 36, "结束准备时间，立即开始下一波。");
            if (!Map.Contains(mouse) || plan.HasValue || attackCursor || holdCursor || dragging) return;
            object target = HitTarget(World(mouse));
            var u = target as Unit;
            var d = target as Deposit;
            var b = target as Building;
            var gear = target as Equipment;
            string text = gear != null ? gear.Name + " · " + gear.Detail + " · 右键装备" : u != null && u.Down ? "右键救援 · 先选择一名己方单位" : d != null ? NodeStatus(d) + " · 储量 " + d.Stock + (d.CanRenew ? d.NeedsReplant ? " · 村民右键补种" : " · Shift + 右键补种" : " · 不可再生") :
                battle.CanRepairBuilding(b) ? "耐久 " + b.Hp + " / " + b.MaxHp + " · 选中修理工后右键维修" :
                b != null && b.Enemy ? battle.AreHostile(0, b.Side) ? "选中战斗单位后，右键进攻" + Battle.BuildingName(b) : "盟友 · " + Battle.BuildingName(b.Type) :
                b != null && b.Ready && Battle.IsProducer(b.Type) ? CropStatus(b) + " · 村民右键生产" :
                b != null && b.Ready && b.Type == BuildingType.Clinic ? "选中医庐后右键设集结点 · 受伤单位可右键送医" :
                b != null && b.Ready && b.Type == BuildingType.Barracks ? "选中兵营后右键战场 · 设置集结点" : null;
            if (text != null) Hint(g, mouse.X + 18, mouse.Y + 19, text);
        }

        void Hint(Graphics g, float x, float y, string text)
        {
            float w = Measure(g, text, 13) + 25;
            x = Math.Min(x, 1415 - w);
            Art.Plaque(g, x, y, w, 32, Art.C(0x152521), Art.C(0x70846e));
            Label(g, text, x + 12, y + 7, 13, Art.Paper);
        }

        void DrawOverlay(Graphics g)
        {
            if (battle.Phase == Phase.Lost)
            {
                DrawDefeatOverlay(g);
                return;
            }
            Art.Rect(g, Art.A(193, Art.Ink), 0, 0, ViewWidth, ViewHeight);
            Art.Plaque(g, 426, 246, 588, 452, Art.Panel, Art.C(0x6f765e));
            Brand(g, 689, 276, 62);
            string title = paused ? "战斗暂停" : battle.IsSkirmish ? "攻防获胜" : battle.HasNextStage ? "第 " + (battle.StageIndex + 1) + " 关完成" : "战役完成";
            CenterText(g, title, 720, 357, 39, Art.Paper, true);
            string detail = paused ? "开局、结算及退出时，保存到自动档。" : battle.IsSkirmish ? "敌军指挥所已攻破，" + battle.Field.Name + "由我方控制。" : battle.HasNextStage
                ? "守住" + battle.Field.Name + "。部队和科技将转进" + Battlefield.Stages[battle.StageIndex + 1].Name + "。"
                : "断脊山口的号角停了，通往青溪村的道路恢复畅通。";
            CenterText(g, detail, 720, 425, 17, Art.Muted);
            if (Finished)
            {
                CenterText(g, "击退敌军  " + battle.Defeated + "      治疗归队  " + battle.Recovered + "      未能获救  " + battle.LostUnits, 720, 478, 16, Art.Amber, true);
                if (saveStatusError)
                    CenterText(g, saveStatus, 720, 514, 13, Art.Red);
                Button(g, OverlayPrimary, battle.IsSkirmish ? "再打一局" : battle.HasNextStage ? "进入下一关" : "再守一夜", true);
            }
            else
            {
                DrawPauseSaveActions(g);
                Button(g, OverlayPrimary, "继续战斗", true);
            }
            Button(g, OverlayLeft, Finished ? "操作指南" : "重开本局", false);
            Button(g, OverlayRight, Finished ? "返回标题" : "保存并返回标题", false);
        }

        static readonly RectangleF GuideBack = new RectangleF(465, 659, 510, 42);

        void DrawGuide(Graphics g)
        {
            Art.Rect(g, Art.A(218, Art.Ink), 0, 0, ViewWidth, ViewHeight);
            Art.Plaque(g, 420, 158, 600, 572, Art.Panel, Art.C(0x6f765e));
            Label(g, "操作指南", 461, 188, 33, Art.Paper, true, true);
#if MACOS
            Label(g, "单指点己方单位选择；选中后点空地、敌人或资源下令。", 463, 242, 14, Art.Muted);
#else
            Label(g, "守住各关的议事堂，击退每一波敌军。", 463, 242, 16, Art.Muted);
#endif
            GuideRow(g, 276, "farm", "资源生产", "右键枯林或空谷地补种。工坊解锁自动派工，工业解锁均衡。");
            GuideRow(g, 329, "tower", "建造与部署", "完工后点队列项，再左键放置。仓库扩充库存，民居增加人口。");
            GuideRow(g, 382, "flag", "兵营训练与集结", "点击兵种排队，Shift 批量，右键队列取消。右键战场或雷达设置集结点。");
            GuideRow(g, 435, "medic", "医护救援", "医庐可批量训练医护兵。右键设集结点，伤员康复后自动归队。");
            GuideRow(g, 488, "swords", "晋升与装备", "合适兵种自动拾取附近更好的装备。也可选中单位后右键指定战利品。");
            GuideRow(g, 541, "repair", "建筑维修", "修理工可随队行动。研究工程学后，自动修理附近建筑并归队。");
            Label(g, "S 平分或切换所选单位   ·   Z / X / C / B / N / J / D 按兵种筛选", 463, 608, 13, Art.Amber);
            Label(g, "Ctrl + 数字保存编队   ·   数字召回   ·   双按数字定位   ·   空格暂停", 463, 634, 12, Art.Muted);
            Button(g, GuideBack, menu ? "返回标题" : "返回战场", true);
        }

        void GuideRow(Graphics g, float y, string icon, string title, string detail)
        {
            Art.Plaque(g, 463, y, 42, 42, Art.PanelLight, Art.Edge);
            Art.Icon(g, icon, 471, y + 8, 26, Art.Jade);
            Label(g, title, 521, y, 16, Art.Paper, true);
            Label(g, detail, 521, y + 26, 12, Art.Muted);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            TrackMouse(e.Location);
            if (pan == Pan.RightPending && Battle.DistanceSquared(mouse, grabPoint) > 6 * 6) pan = Pan.Grab;
            if (pan == Pan.Grab) DragCamera();
            else if (pan == Pan.Overview) PanFromOverview(mouse);
            if (dragging && Battle.Distance(mouse, dragStart) > 6) dragMoved = true;
            UpdateCursor();
            if (pan == Pan.Grab || pan == Pan.Overview || !BattleFlowing || !runTimer) Invalidate();
        }

#if MACOS
        protected override void OnScroll(Point location, float deltaX, float deltaY)
        {
            if (!BattleFlowing || dragging || pan != Pan.None || !Map.Contains(ToView(location))) return;
            MoveCamera(camera.X - deltaX / (ViewScale * zoom), camera.Y + deltaY / (ViewScale * zoom));
            Invalidate();
        }

        protected override void OnWheelZoom(Point location, float steps) { ZoomMap(location, steps); }
#else
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ZoomMap(e.Location, e.Delta / 120f);
        }
#endif

        void TrackMouse(Point location)
        {
            mouse = ToView(location);
            mouseInClient = ClientRectangle.Contains(location);
        }

        void BeginGrab(MouseButtons button)
        {
            pan = button == MouseButtons.Right ? Pan.RightPending : Pan.Grab;
            grabButton = button;
            grabPoint = mouse;
            Capture = true;
        }

        void DragCamera()
        {
            MoveCamera(camera.X + (grabPoint.X - mouse.X) / zoom, camera.Y + (grabPoint.Y - mouse.Y) / zoom);
            grabPoint = mouse;
        }

        void UpdateCursor()
        {
            if (pan == Pan.Grab) Cursor = Cursors.SizeAll;
            else if (BattleFlowing && holdCursor && (Map.Contains(mouse) || Minimap.Contains(mouse))) Cursor = Cursors.Cross;
            else if (BattleFlowing && (pan == Pan.Overview || Minimap.Contains(mouse))) Cursor = Cursors.Hand;
            else if (BattleFlowing && (plan.HasValue || attackCursor) && Map.Contains(mouse)) Cursor = Cursors.Cross;
            else Cursor = Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            mouseInClient = false;
            if (!dragging && pan == Pan.None) mouse = new PointF(-50, -50);
            if (!BattleFlowing || !runTimer) Invalidate();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture)
            {
                dragging = false;
                pan = Pan.None;
                UpdateCursor();
            }
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            dragging = false;
            ClearPan();
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            arrows.Remove(e.KeyCode);
            base.OnKeyUp(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            TrackMouse(e.Location);
            if (pan != Pan.None) return;
            if (e.Button == MouseButtons.Middle && !dragging && BattleFlowing && Map.Contains(mouse))
            {
                BeginGrab(MouseButtons.Middle);
            }
            else if (e.Button == MouseButtons.Right)
            {
                if (!dragging && BattleFlowing && !CancelFromSidebar(true) && !ClickRoleFilter(true))
                {
                    if (Map.Contains(mouse)) BeginGrab(MouseButtons.Right);
                    else if (plan.HasValue || attackCursor || holdCursor) { placement = null; attackCursor = holdCursor = false; }
                    else if (Minimap.Contains(mouse) && selectedBuilding != null && selectedBuilding.SupportsRally)
                        battle.SetRally(selectedBuilding, OverviewWorld(mouse));
                }
            }
            else if (e.Button == MouseButtons.Left)
            {
                if (savePicker != SavePicker.None) ClickSavePicker();
                else if (guide) { if (GuideBack.Contains(mouse)) guide = false; }
                else if (waveReportOpen) ClickWaveReport();
                else if (menu)
                {
                    if (stagePickerOpen) ClickStagePicker(e.Clicks > 1);
                    else ClickTitleActions(e.Clicks > 1);
                }
                else if (storyOpen && !Finished) { if (StoryContinue.Contains(mouse)) storyOpen = false; }
                else if (paused || Finished) ClickOverlay();
                else if (PauseBox.Contains(mouse)) Pause();
                else if (SoundBox.Contains(mouse)) muted = !muted;
                else if (Early.Contains(mouse)) battle.StartWave();
                else if (HoldButton.Contains(mouse)) ChooseHold();
                else if (HasWaveReport && WaveReportButton.Contains(mouse)) OpenWaveReport();
                else if (Minimap.Contains(mouse))
                {
                    if (holdCursor) PlaceHoldOrder(OverviewWorld(mouse));
                    else
                    {
                        PanFromOverview(mouse);
                        pan = Pan.Overview;
                        Capture = true;
                    }
                }
                else if (Map.Contains(mouse))
                {
                    if (holdCursor) PlaceHoldOrder(World(mouse));
                    else if (attackCursor)
                    {
                        PointF point = World(mouse);
                        battle.AttackOrder(selected, HitTarget(point), point, activeSquad >= 0 ? squads[activeSquad] : null);
                        attackCursor = false;
                    }
                    else if (plan.HasValue)
                    {
                        Building building = battle.PlacePrepared(placement, World(mouse), selected);
                        if (building != null) { ClearSelection(); selectedBuilding = building; placement = null; }
                    }
                    else
                    {
                        dragging = true; dragMoved = false; dragStart = mouse;
                        appendSelection = (ModifierKeys & Keys.Shift) == Keys.Shift;
                        Capture = true;
                    }
                }
                else
                {
                    if (!ClickRoleFilter(false) && !ClickWorkerMode())
                    {
                        for (int i = 0; i < squads.Length; i++) if (SquadBox(i).Contains(mouse)) RecallSquad(i);
                        ClickSidebar();
                    }
                }
            }
            UpdateCursor();
            Invalidate();
        }

        void ClickSidebar()
        {
            for (int i = 0; i < TabNames.Length; i++)
                if (TabBox(i).Contains(mouse)) { ChangeTab((CommandTab)i); return; }
            if (commandTab == CommandTab.Build && !ClickConstructionQueue(false))
                for (int i = 0; i < Plans.Length; i++) if (PlanBox(i).Contains(mouse)) ChoosePlan(i);
            if (commandTab == CommandTab.Recruit)
            {
                if (TrainingTabBox(BuildingType.Barracks).Contains(mouse)) trainingQueueType = BuildingType.Barracks;
                else if (TrainingTabBox(BuildingType.Clinic).Contains(mouse)) trainingQueueType = BuildingType.Clinic;
                else if (!CancelFromSidebar(false))
                    for (int i = 0; i < Recruits.Length; i++) if (RecruitBox(i).Contains(mouse)) Recruit(i, (ModifierKeys & Keys.Shift) != 0);
            }
            if (commandTab == CommandTab.Research)
            {
                if (EraBox.Contains(mouse) && battle.NextEraTech.HasValue) battle.StartResearch(battle.NextEraTech.Value);
                for (int i = 0; i < Technologies.Length; i++) if (TechBox(i).Contains(mouse)) battle.StartResearch(Technologies[i]);
            }
        }

        bool CancelFromSidebar(bool rightClick)
        {
            if (commandTab == CommandTab.Build && rightClick) return ClickConstructionQueue(true);
            if (commandTab != CommandTab.Recruit) return false;
            Building building = CurrentTrainingBuilding(trainingQueueType);
            int index = QueueSlotAt(mouse);
            if (building != null && index >= 0 && index < building.Training.Count && (rightClick || CancelBox(index).Contains(mouse)))
                return battle.CancelTraining(building, index);
            if (!rightClick) return false;

            for (int i = 0; i < Recruits.Length; i++)
            {
                Role role = Recruits[i];
                if (!Battle.UsesTrainingQueue(role) || !RecruitBox(i).Contains(mouse)) continue;
                building = CurrentTrainingBuilding(Battle.RecruitAt(role));
                if (building == null) return false;
                int last = building.Training.FindLastIndex(order => order.Role == role);
                if (last >= 0 && battle.CancelTraining(building, last))
                {
                    FocusTrainingBuilding(building);
                    return true;
                }
                return false;
            }
            return false;
        }

        void ChangeTab(CommandTab tab)
        {
            commandTab = tab;
            if (tab != CommandTab.Build) placement = null;
            attackCursor = false;
            holdCursor = false;
        }

        void ClickOverlay()
        {
            if (battle.Phase == Phase.Lost)
            {
                ClickDefeatOverlay();
                return;
            }
            if (!Finished && PauseSave.Contains(mouse)) OpenSavePicker(SavePicker.Save);
            else if (!Finished && PauseLoad.Contains(mouse)) { if (HasSlotFiles) OpenSavePicker(SavePicker.Load); }
            else if (OverlayPrimary.Contains(mouse)) { if (Finished) AdvanceCampaign(); else paused = false; }
            else if (OverlayLeft.Contains(mouse)) { if (Finished) guide = true; else RestartCurrentStage(); }
            else if (OverlayRight.Contains(mouse)) SaveAndReturn();
            else if (PauseBox.Contains(mouse) && !Finished) paused = false;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            TrackMouse(e.Location);
            if ((pan == Pan.Grab || pan == Pan.RightPending) && e.Button == grabButton)
            {
                if (BattleFlowing)
                {
                    if (pan == Pan.RightPending && Battle.DistanceSquared(mouse, grabPoint) <= 6 * 6)
                        IssueBattlefieldOrder(grabPoint);
                    else DragCamera();
                }
                pan = Pan.None;
                Capture = false;
                UpdateCursor();
                Invalidate();
                return;
            }
            if (pan == Pan.Overview && e.Button == MouseButtons.Left)
            {
                if (BattleFlowing) PanFromOverview(mouse);
                pan = Pan.None;
                Capture = false;
                UpdateCursor();
                Invalidate();
                return;
            }
            if (e.Button != MouseButtons.Left || !dragging) return;
#if MACOS
            if (Battle.Distance(mouse, dragStart) > 6) dragMoved = true;
            if (!dragMoved && BattleFlowing && TryPrimaryOrder())
            {
                Capture = false;
                Invalidate();
                return;
            }
#endif
            if (!appendSelection) ClearSelection();
            else otherHalf = null;
            activeSquad = -1;
            if (dragMoved)
            {
                RectangleF box = RectangleF.Intersect(DragRect(), Map);
                List<Unit> group = battle.Units.FindAll(u => !u.Enemy && u.Active && box.Contains(ScreenPoint(Battle.Plus(u.Pos, 0, -12))));
                if (group.Count > 0) { selectedBuilding = null; inspected = null; selectedDeposit = null; }
                foreach (Unit u in group) if (!selected.Contains(u)) selected.Add(u);
            }
            else
            {
                var target = Map.Contains(mouse) ? HitTarget(World(mouse)) : null;
                var u = target as Unit;
                if (u != null && !u.Enemy && u.Active)
                {
                    selectedBuilding = null; inspected = null; selectedDeposit = null;
                    if (appendSelection && selected.Contains(u)) selected.Remove(u);
                    else if (!selected.Contains(u)) selected.Add(u);
                }
                else if (!appendSelection || selected.Count == 0)
                {
                    selectedBuilding = target as Building; inspected = u; selectedDeposit = target as Deposit;
                    if (selectedBuilding != null && selectedBuilding.SupportsRally)
                    {
                        FocusTrainingBuilding(selectedBuilding);
                        ChangeTab(CommandTab.Recruit);
                    }
                }
            }
            dragging = false;
            Capture = false;
            Invalidate();
        }

#if MACOS
        bool TryPrimaryOrder()
        {
            if (selected.Count == 0 || !Map.Contains(mouse)) return false;

            object target = HitTarget(World(mouse));
            var producer = target as Building;
            bool resource = target is Deposit || (producer != null && !producer.Enemy && producer.Ready && Battle.IsProducer(producer.Type));
            bool canGather = resource && selected.Exists(u => u.Active && u.Role == Role.Worker && u.Passenger == null);
            bool canRepair = battle.CanRepairBuilding(producer) && selected.Exists(u => u.Active && u.Role == Role.Engineer);
            if (target != null && !battle.HostilePosition(target).HasValue && !canGather && !canRepair) return false;

            IssueBattlefieldOrder(mouse);
            return true;
        }
#endif

        void IssueBattlefieldOrder(PointF position)
        {
            if (plan.HasValue || attackCursor || holdCursor) { placement = null; attackCursor = holdCursor = false; return; }
            PointF point = World(position);
            object target = HitTarget(point);
            if (selectedBuilding != null && selectedBuilding.SupportsRally)
                battle.SetRally(selectedBuilding, target == selectedBuilding ? (PointF?)null : point);
            else battle.Issue(selected, target, point, (ModifierKeys & Keys.Shift) != 0, activeSquad >= 0 ? squads[activeSquad] : null);
        }

        RectangleF DragRect() { return RectangleF.FromLTRB(Math.Min(mouse.X, dragStart.X), Math.Min(mouse.Y, dragStart.Y), Math.Max(mouse.X, dragStart.X), Math.Max(mouse.Y, dragStart.Y)); }

        object HitTarget(PointF p)
        {
            Unit best = null; float distance = float.MaxValue;
            foreach (Unit u in battle.Units)
            {
                if (!u.Active || Math.Abs(p.X - u.Pos.X) > 13 || p.Y < u.Pos.Y - 32 || p.Y > u.Pos.Y + 7) continue;
                float d = Battle.Distance(p, Battle.Plus(u.Pos, 0, -12));
                if (d < distance) { distance = d; best = u; }
            }
            if (best != null) return best;
            foreach (Equipment item in battle.GroundEquipment)
                if (DistanceToEquipment(p, item) <= 13 * 13) return item;
            foreach (Unit u in battle.Units)
            {
                if (!u.Down || u.Dead || u.Carrier != null || u.InClinic != null) continue;
                if (Math.Abs(p.X - u.Pos.X) < 43 && p.Y >= u.Pos.Y - 34 && p.Y < u.Pos.Y + 9) return u;
            }
            for (int i = battle.Buildings.Count - 1; i >= 0; i--)
            {
                Building b = battle.Buildings[i];
                float low = b.Type == BuildingType.Wall || b.Type == BuildingType.Tower || b.Type == BuildingType.Pulse ? 14 : 48;
                float width = Battle.IsProducer(b.Type) ? 39 : b.Radius + 6;
                if (b.Alive && Math.Abs(p.X - b.Pos.X) <= width && p.Y >= b.Pos.Y - (b.Ready ? Art.BuildingHeight(b.Type) : 30) && p.Y <= b.Pos.Y + low) return b;
            }
            foreach (Deposit d in battle.Deposits)
            {
                if (Math.Abs(p.X - d.Pos.X) <= d.Radius + 8 && p.Y >= d.Pos.Y - (d.Type == Resource.Wood ? 65 : 28) && p.Y <= d.Pos.Y + 50) return d;
            }
            return null;
        }

        static float DistanceToEquipment(PointF p, Equipment item) { return Battle.DistanceSquared(p, Battle.Plus(item.Pos, 0, -7)); }

        void ChoosePlan(int i)
        {
            ChangeTab(CommandTab.Build);
            BuildingType type = Plans[i];
            ConstructionOrder ready = battle.Construction.Find(order => order.Type == type && order.Ready);
            if (ready != null) SelectPrepared(ready);
            else { placement = null; battle.QueueConstruction(type); }
        }

        void Recruit(int i, bool batch = false)
        {
            ChangeTab(CommandTab.Recruit);
            Role role = Recruits[i];
            if (Battle.UsesTrainingQueue(role))
            {
                trainingQueueType = Battle.RecruitAt(role);
                Building building = CurrentTrainingBuilding(trainingQueueType);
                if (battle.QueueTraining(building, role, batch ? Battle.TrainingLimit : 1) > 0) FocusTrainingBuilding(building);
                return;
            }
            Unit unit = battle.Recruit(role, selectedBuilding);
            if (unit == null) return;
            if (selectedBuilding != null && selectedBuilding.Type == Battle.RecruitAt(role) && selectedBuilding.Ready && selectedBuilding.Alive) return;
            ClearSelection(); selected.Add(unit); placement = null;
        }

        void ClearSelection()
        {
            selected.Clear();
            otherHalf = null;
            selectedBuilding = null;
            selectedDeposit = null;
            inspected = null;
            activeSquad = -1;
            attackCursor = holdCursor = false;
        }
        void SelectRole(bool military)
        {
            ClearSelection(); placement = null;
            selected.AddRange(battle.Units.FindAll(u => !u.Enemy && u.Active && (military ? u.Role != Role.Worker : u.Role == Role.Worker)));
        }

        void SaveSquad(int slot)
        {
            if (selected.Count == 0) { battle.Alert("先框选要编入队伍的单位"); return; }
            squads[slot] = new List<Unit>(selected);
            squadAssignedAt[slot] = ++squadAssignment;
            activeSquad = slot;
            battle.Alert("编队 " + (slot + 1) % 10 + " 已保存 · " + selected.Count + " 名单位");
        }

        void RecallSquad(int slot)
        {
            List<Unit> squad = squads[slot];
            if (squad == null) { battle.Alert("先选中单位，再按 Ctrl + " + (slot + 1) % 10 + " 保存编队"); return; }
            squad.RemoveAll(u => u.Dead);
            ClearSelection(); placement = null;
            foreach (Unit u in squad) if (u.Active) selected.Add(u);
            if (selected.Count == 0) { battle.Alert("这支编队目前无人可以行动"); return; }
            activeSquad = slot;
            long now = watch.ElapsedMilliseconds;
            if (slot == lastRecall && now - lastRecallTime < 340)
            {
                PointF center = PointF.Empty;
                foreach (Unit u in selected) center = Battle.Plus(center, u.Pos.X, u.Pos.Y);
                CenterCamera(new PointF(center.X / selected.Count, center.Y / selected.Count));
                lastRecall = -1;
                battle.Alert("已定位编队 " + (slot + 1) % 10);
            }
            else
            {
                lastRecall = slot;
                lastRecallTime = now;
                battle.Alert("已选择编队 " + (slot + 1) % 10 + " · " + selected.Count + " 名单位");
            }
        }

        void ChooseAttack()
        {
            if (!selected.Exists(u => u.Active && u.Damage > 0 && u.Passenger == null)) { battle.Alert("先选择要进攻的战士"); return; }
            attackCursor = true; placement = null;
            holdCursor = false;
            battle.Alert("左键选择进攻位置 · 右键或 Esc 取消");
        }

        void Pause() { dragging = false; ClearPan(); paused = !paused; Invalidate(); }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            if (savePicker != SavePicker.None) { PressPickerKey(key); return true; }
            if (waveReportOpen)
            {
                if (key == Keys.Enter) ConfirmWaveReport();
                else if (key == Keys.Escape || key == Keys.F3) CloseWaveReport();
                return true;
            }
            if (key == Keys.F1) { guide = !guide; dragging = false; ClearPan(); Invalidate(); return true; }
            if (guide)
            {
                if (key == Keys.Escape || key == Keys.Enter) { guide = false; Invalidate(); }
                return true;
            }
            if (key == Keys.M) { muted = !muted; Invalidate(); return true; }
            if (key == Keys.F3 && !menu && HasWaveReport) { OpenWaveReport(); return true; }
            if (key == Keys.F5 || key == Keys.F9)
            {
                if ((msg.LParam.ToInt64() & (1L << 30)) == 0)
                {
                    if (key == Keys.F9) OpenSavePicker(SavePicker.Load);
                    else if (CanSaveCampaign) OpenSavePicker(SavePicker.Save);
                }
                return true;
            }
            if (menu)
            {
                if (stagePickerOpen) { PressStagePickerKey(key); return true; }
                if (key == Keys.L) { OpenStagePicker(); return true; }
                if (key == Keys.Enter || key == Keys.Space) { ContinueTitle(); return true; }
                if (key == Keys.Up || key == Keys.Down)
                {
                    titleSlot = MoveSlot(titleSlot, key == Keys.Up ? -1 : 1, 0);
                    Invalidate();
                    return true;
                }
                return base.ProcessCmdKey(ref msg, keyData);
            }
            if (Finished)
            {
                if ((key == Keys.Enter || key == Keys.R) && (msg.LParam.ToInt64() & (1L << 30)) != 0) return true;
                if (battle.Phase == Phase.Lost) PressDefeatKey(key);
                else if (key == Keys.Enter || key == Keys.R) AdvanceCampaign();
                else if (key == Keys.Escape) OpenMenu();
                return true;
            }
            if (key == Keys.F2 || storyOpen)
            {
                if (key == Keys.F2) { storyOpen = !storyOpen; dragging = false; ClearPan(); }
                else if (key == Keys.Enter || key == Keys.Escape || key == Keys.Space) storyOpen = false;
                Invalidate();
                return true;
            }
            if (key == Keys.Escape || key == Keys.Space)
            {
                if (key == Keys.Escape && (plan.HasValue || attackCursor || holdCursor)) { placement = null; attackCursor = holdCursor = false; }
                else Pause();
                UpdateCursor(); Invalidate();
                return true;
            }
            if (!paused)
            {
                int number = key >= Keys.D0 && key <= Keys.D9 ? key - Keys.D0 : key >= Keys.NumPad0 && key <= Keys.NumPad9 ? key - Keys.NumPad0 : -1;
                if (number >= 0)
                {
                    if ((keyData & Keys.Alt) != 0)
                    {
                        int planNumber = number == 0 ? 10 : number;
                        if (planNumber <= Plans.Length) ChoosePlan(planNumber - 1);
                    }
                    else if ((keyData & Keys.Control) != 0) SaveSquad((number + 9) % 10);
                    else if ((msg.LParam.ToInt64() & (1L << 30)) == 0) RecallSquad((number + 9) % 10);
                }
                else if (key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down)
                {
                    if (arrows.Add(key) && !dragging && pan == Pan.None) PanByArrows(14);
                }
                else if (key == Keys.A) SelectRole(true);
                else if (key == Keys.V) SelectRole(false);
                else if (key == Keys.G) ChooseAttack();
                else if (keyData == Keys.S)
                {
                    if ((msg.LParam.ToInt64() & (1L << 30)) == 0) SplitSelection();
                }
                else if (keyData == (Keys.Shift | Keys.S)) ChooseHold();
                else if (key == Keys.T) ChangeTab(commandTab == CommandTab.Research ? CommandTab.Build : CommandTab.Research);
                else if (key == Keys.Q) Recruit(0);
                else if (key == Keys.E) Recruit(1, (keyData & Keys.Shift) != 0);
                else if (key == Keys.F) Recruit(2, (keyData & Keys.Shift) != 0);
                else if (key == Keys.H) Recruit(3, (keyData & Keys.Shift) != 0);
                else if (key == Keys.U) Recruit(4, (keyData & Keys.Shift) != 0);
                else if (key == Keys.I) Recruit(5, (keyData & Keys.Shift) != 0);
                else if (key == Keys.K) Recruit(6, (keyData & Keys.Shift) != 0);
                else if ((keyData & Keys.Modifiers) != Keys.None || !FilterByKey(key)) return base.ProcessCmdKey(ref msg, keyData);
                UpdateCursor();
                Invalidate();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

#if QA
        public void RenderChecks(string folder)
        {
            SaveFrame(Path.Combine(folder, "title.png"));
            ResetBattle(0);
            SaveFrame(Path.Combine(folder, "battle.png"));
            SelectRole(false); ChoosePlan(0); mouse = new PointF(638, 327);
            SaveFrame(Path.Combine(folder, "placement.png"));
            guide = true;
            SaveFrame(Path.Combine(folder, "guide.png"));
        }

        void SaveFrame(string path)
        {
            using (var image = new Bitmap(ViewWidth, ViewHeight))
            {
                using (var g = Graphics.FromImage(image)) DrawView(g);
                image.Save(path, ImageFormat.Png);
            }
        }
#endif
    }

    sealed class Tones : IDisposable
    {
        readonly Dictionary<string, SoundPlayer> sounds = new Dictionary<string, SoundPlayer>();

        public Tones()
        {
            sounds["command"] = Create(new[] { 465.0 }, .08, .11);
            sounds["raid"] = Create(new[] { 153.0, 128.0, 194.0 }, .15, .21);
            sounds["complete"] = Create(new[] { 415.3, 523.3, 622.3 }, .10, .12);
        }

        static SoundPlayer Create(double[] notes, double seconds, double volume)
        {
            int rate = 16000, length = (int)(rate * seconds);
            var stream = new MemoryStream();
            var w = new BinaryWriter(stream);
            int data = length * notes.Length * 2;
            w.Write(0x46464952); w.Write(36 + data); w.Write(0x45564157);
            w.Write(0x20746d66); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(0x61746164); w.Write(data);
            foreach (double hz in notes) for (int i = 0; i < length; i++)
            {
                double f = i / (double)length;
                double oscillation = Math.Sin(Math.PI * 2 * hz * i / rate) * .81 + Math.Sin(Math.PI * 4 * hz * i / rate) * .19;
                w.Write((short)(oscillation * volume * Math.Min(1, f * 15) * (1 - f) * (1 - f) * short.MaxValue));
            }
            w.Flush(); stream.Position = 0;
            return new SoundPlayer(stream);
        }

        public void Play(string sound)
        {
            try { sounds[sound].Play(); }
            catch (InvalidOperationException) { }
            catch (TimeoutException) { }
        }

        public void Dispose() { foreach (var sound in sounds.Values) { sound.Stream.Dispose(); sound.Dispose(); } }
    }
}
