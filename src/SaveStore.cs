using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Security;
using System.Text;
using System.Xml;

namespace Qingxi
{
    [DataContract]
    sealed class SavedBattle
    {
        [DataMember(IsRequired = true)] public List<Unit> Units;
        [DataMember(IsRequired = true)] public List<Building> Buildings;
        [DataMember(IsRequired = true)] public List<Deposit> Deposits;
        [DataMember(IsRequired = true)] public List<ConstructionOrder> Construction;
        [DataMember(IsRequired = true)] public List<Equipment> GroundEquipment;
        [DataMember(IsRequired = true)] public List<Effect> Effects;
        [DataMember(IsRequired = true)] public List<string> Log;
        [DataMember(IsRequired = true)] public Building Hall;
        [DataMember(IsRequired = true)] public Role[] Reinforcements;
        [DataMember(IsRequired = true)] public bool[] Technologies;
        [DataMember(IsRequired = true)] public int[] Bank;
        [DataMember] public Phase Phase;
        [DataMember] public Era Age;
        [DataMember] public Tech? Researching;
        [DataMember] public float Elapsed, Countdown, SpawnClock, ResearchProgress, NoticeTime;
        [DataMember] public int Wave, Gathered, Built, Recovered, Defeated, LostUnits, FarmFood, Equipped;
        [DataMember] public int Spawned, Serial, RandomDraws;
        [DataMember] public string Notice;
        [DataMember(EmitDefaultValue = false)] public WaveBattleReport WaveSevenReport;
        [DataMember(EmitDefaultValue = false)] public int MapRevision;
        [DataMember(EmitDefaultValue = false)] public int StageIndex;
        [DataMember(EmitDefaultValue = false)] public RivalBase Rival;
        [DataMember(EmitDefaultValue = false)] public ArenaMatch Arena;
    }

    [DataContract]
    sealed class CampaignSave
    {
        [DataMember(IsRequired = true)] public int Version = 1;
        [DataMember(EmitDefaultValue = false)] public DateTime SavedUtc;
        [DataMember(EmitDefaultValue = false)] public Guid CampaignId;
        [DataMember(EmitDefaultValue = false)] public bool WaveCheckpoint;
        [DataMember(IsRequired = true)] public SavedBattle Battle;
        [DataMember(IsRequired = true)] public List<Unit>[] Squads;
        [DataMember(IsRequired = true)] public int[] SquadAssignedAt;
        [DataMember] public int SquadAssignment, ActiveSquad, SeenChapter, CommandTab;
        [DataMember] public PointF Camera;
        [DataMember(EmitDefaultValue = false)] public float CameraZoom;
        [DataMember] public bool StoryOpen;
        [DataMember(EmitDefaultValue = false)] public bool WaveReportOpen;
        [DataMember] public List<Unit> Selection;
        [DataMember] public Building SelectedBuilding, FocusedBarracks;
        [DataMember(EmitDefaultValue = false)] public Building FocusedClinic;
        [DataMember(EmitDefaultValue = false)] public BuildingType? TrainingQueueType;
        [DataMember] public Deposit SelectedDeposit;
        [DataMember] public Unit Inspected;
        [DataMember] public ConstructionOrder Placement;
    }

    enum SaveSlot { Automatic, Manual1, Manual2, Manual3 }
    enum SaveSlotState { Empty, Ready, Damaged }

    struct SaveSlotInfo
    {
        public SaveSlotState State;
        public int Wave, StageIndex, ArenaOpponents;
        public Guid CampaignId;
        public Era Age;
        public Phase Phase;
        public DateTime SavedUtc;
        public bool Backup, Legacy;
    }

    sealed class SavedCheckpoint
    {
        public CampaignSave Save;
        public SaveSlotInfo Info;
    }

    sealed class SaveStore
    {
        const int ByteLimit = 4 * 1024 * 1024;
        public const int SlotCount = 4;
        readonly string directory;
#if MACOS
        readonly DataContractSerializer serializer = new DataContractSerializer(typeof(CampaignSave),
            new DataContractSerializerSettings
            {
                KnownTypes = new[] { typeof(Unit), typeof(Building), typeof(Deposit), typeof(Equipment) },
                MaxItemsInObjectGraph = 120000,
                PreserveObjectReferences = true
            });
#else
        readonly DataContractSerializer serializer = new DataContractSerializer(typeof(CampaignSave),
            new[] { typeof(Unit), typeof(Building), typeof(Deposit), typeof(Equipment) }, 120000, false, true, null);
#endif

        public SaveStore(string directory)
        {
            this.directory = directory;
        }

        public static string SlotName(SaveSlot slot)
        {
            return slot == SaveSlot.Automatic ? "自动存档" : "手动档 " + (int)slot;
        }

        string SlotPath(SaveSlot slot, string extension)
        {
            return Path.Combine(directory, (slot == SaveSlot.Automatic ? "自动存档" : "手动档" + (int)slot) + extension);
        }

        string HistoryDirectory { get { return Path.Combine(directory, "自动存档记录"); } }
        string StageAutomaticDirectory { get { return Path.Combine(directory, "关卡自动存档"); } }
        string ProgressDirectory { get { return Path.Combine(directory, "关卡进度"); } }

        string StageProgressPath(int cleared) { return Path.Combine(ProgressDirectory, "第" + cleared + "关.done"); }

        public int ReadStageProgress(IEnumerable<SaveSlotInfo> slots)
        {
            int stageCount = Battlefield.CampaignStages;
            int cleared = 0;
            for (int i = stageCount; i > 0; i--)
                if (File.Exists(StageProgressPath(i))) { cleared = i; break; }

            foreach (SaveSlotInfo slot in slots)
                if (slot.State == SaveSlotState.Ready && slot.StageIndex < stageCount)
                    cleared = Math.Max(cleared, slot.StageIndex + (slot.Phase == Phase.Won ? 1 : 0));

            if (cleared == stageCount || !Directory.Exists(HistoryDirectory)) return cleared;
            foreach (string folder in Directory.EnumerateDirectories(HistoryDirectory))
            {
                Guid campaign;
                if (!Guid.TryParseExact(Path.GetFileName(folder), "N", out campaign)) continue;
                for (int stage = stageCount - 1; stage >= cleared; stage--)
                {
                    // Older campaigns may only have a victory or an opening checkpoint for the next level.
                    if (ProvesStageProgress(campaign, stage, Battlefield.Stages[stage].Waves, Phase.Won)) { cleared = stage + 1; break; }
                    if (stage > cleared && ProvesStageProgress(campaign, stage, 0, Phase.Ready)) cleared = stage;
                }
                if (cleared == stageCount) break;
            }
            return cleared;
        }

        bool ProvesStageProgress(Guid campaign, int stage, int wave, Phase phase)
        {
            foreach (string extension in new[] { ".xml", ".bak" })
            {
                SavedCheckpoint saved = ReadAutomaticFile(CheckpointPath(campaign, stage, wave, extension), extension == ".bak", settlement: true);
                if (saved != null && saved.Save.CampaignId == campaign && saved.Info.StageIndex == stage &&
                    saved.Info.Wave == wave && saved.Info.Phase == phase) return true;
            }
            return false;
        }

        public void RecordStageProgress(int cleared)
        {
            if (cleared <= 0 || cleared > Battlefield.CampaignStages) return;
            string path = StageProgressPath(cleared);
            if (File.Exists(path)) return;
            Directory.CreateDirectory(ProgressDirectory);
            // A marker is a completed level. Creating one cannot roll back any other completion.
            using (var marker = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite))
                marker.Flush(true);
        }

        string CheckpointPath(Guid campaignId, int stage, int wave, string extension)
        {
            return Path.Combine(HistoryDirectory, campaignId.ToString("N"), CheckpointPrefix(stage) + wave + extension);
        }

        static string CheckpointPrefix(int stage) { return (stage == 0 ? "" : "第" + (stage + 1) + "关-") + "波次"; }
        string StageAutomaticPath(int stage, string extension) { return Path.Combine(StageAutomaticDirectory, "第" + (stage + 1) + "关" + extension); }

        string[] LegacyAutomaticPaths()
        {
            return new[]
            {
                SlotPath(SaveSlot.Automatic, ".xml"), SlotPath(SaveSlot.Automatic, ".bak"),
                Path.Combine(directory, "自动存档-波次.xml"), Path.Combine(directory, "自动存档-波次.bak"),
                Path.Combine(directory, "自动存档-开局.xml"), Path.Combine(directory, "自动存档-开局.bak")
            };
        }

        public SaveSlotInfo[] ListSlots()
        {
            var slots = new SaveSlotInfo[SlotCount];
            for (int index = 0; index < slots.Length; index++)
            {
                try { Read((SaveSlot)index, out slots[index]); }
                catch (FileNotFoundException) { }
                catch (Exception error)
                {
                    if (!IsSaveError(error)) throw;
                    slots[index].State = SaveSlotState.Damaged;
                }
            }
            return slots;
        }

        public SaveSlotInfo Write(SaveSlot slot, CampaignSave save, bool waveCheckpoint = false)
        {
            waveCheckpoint = waveCheckpoint && slot == SaveSlot.Automatic;
            save.SavedUtc = DateTime.UtcNow;
            save.WaveCheckpoint = waveCheckpoint;
            if (waveCheckpoint) return WriteCheckpoint(save);
            if (slot == SaveSlot.Automatic)
                return WriteSnapshot(save, StageAutomaticPath(save.Battle.StageIndex, ".xml"), StageAutomaticPath(save.Battle.StageIndex, ".bak"));
            return WriteSnapshot(save, SlotPath(slot, ".xml"), SlotPath(slot, ".bak"));
        }

        SaveSlotInfo WriteCheckpoint(CampaignSave save)
        {
            return WriteSnapshot(save, CheckpointPath(save.CampaignId, save.Battle.StageIndex, save.Battle.Wave, ".xml"),
                CheckpointPath(save.CampaignId, save.Battle.StageIndex, save.Battle.Wave, ".bak"));
        }

        SaveSlotInfo WriteSnapshot(CampaignSave save, string current, string previous)
        {
            string folder = Path.GetDirectoryName(current);
            Directory.CreateDirectory(folder);
            string staging = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var settings = new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true };
                    using (var writer = XmlWriter.Create(stream, settings)) serializer.WriteObject(writer, save);
                    if (stream.Length > ByteLimit) throw new IOException("存档超过允许的大小。");
                    stream.Flush(true);
                }
                File.SetLastWriteTimeUtc(staging, save.SavedUtc);
                if (File.Exists(current))
                {
                    bool keepBackup = File.Exists(previous) && !CanRead(current);
                    File.Replace(staging, current, keepBackup ? null : previous);
                }
                else File.Move(staging, current);
            }
            finally
            {
                try { File.Delete(staging); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (SecurityException) { }
            }
            return Describe(save, current, false, false);
        }

        bool CanRead(string path)
        {
            try { ReadFile(path); return true; }
            catch (Exception error)
            {
                if (!IsSaveError(error)) throw;
                return false;
            }
        }

        public CampaignSave Read(SaveSlot slot, out SaveSlotInfo info)
        {
            if (slot == SaveSlot.Automatic) return ReadAutomatic(null, out info);
            string main = SlotPath(slot, ".xml"), backup = SlotPath(slot, ".bak");
            string[] candidates = slot == SaveSlot.Manual1
                ? new[] { main, backup, Path.Combine(directory, "战役.xml"), Path.Combine(directory, "战役.bak") }
                : new[] { main, backup };
            return ReadCandidates(candidates, out info);
        }

        public SaveSlotInfo[] ListStageAutomatic()
        {
            var info = new SaveSlotInfo[Battlefield.Stages.Length];
            for (int i = 0; i < info.Length; i++)
            {
                try { ReadAutomatic(i, out info[i]); }
                catch (FileNotFoundException) { }
                catch (Exception error)
                {
                    if (!IsSaveError(error)) throw;
                    info[i].State = SaveSlotState.Damaged;
                }
            }
            return info;
        }

        public CampaignSave ReadAutomatic(int? stage, out SaveSlotInfo info)
        {
            info = new SaveSlotInfo();
            SavedCheckpoint latest = null;
            bool hasFiles = false;
            if (Directory.Exists(HistoryDirectory))
            {
                var files = new DirectoryInfo(HistoryDirectory).EnumerateDirectories()
                    .SelectMany(folder => folder.EnumerateFiles())
                    .Where(file => IsCheckpointFile(file, stage))
                    .OrderByDescending(file => file.LastWriteTimeUtc)
                    .ThenBy(file => file.Extension == ".bak");
                foreach (FileInfo file in files)
                {
                    hasFiles = true;
                    SavedCheckpoint checkpoint = ReadAutomaticFile(file.FullName, file.Extension == ".bak", settlement: true);
                    if (checkpoint == null || (stage.HasValue && checkpoint.Info.StageIndex != stage.Value)) continue;
                    latest = checkpoint;
                    break;
                }
            }

            for (int index = 0; index < Battlefield.Stages.Length; index++)
            {
                if (stage.HasValue && index != stage.Value) continue;
                foreach (string extension in new[] { ".xml", ".bak" })
                {
                    string path = StageAutomaticPath(index, extension);
                    if (!File.Exists(path)) continue;
                    hasFiles = true;
                    SavedCheckpoint saved = ReadAutomaticFile(path, extension == ".bak");
                    if (saved != null && saved.Info.StageIndex == index) KeepNewest(ref latest, saved);
                }
            }

            // A shared legacy backup may be the only exit save for a different level.
            string[] legacy = LegacyAutomaticPaths();
            for (int i = 0; i < legacy.Length; i++)
            {
                if (!File.Exists(legacy[i])) continue;
                SavedCheckpoint saved = ReadAutomaticFile(legacy[i], i % 2 == 1);
                if (!stage.HasValue) hasFiles = true;
                if (saved == null || (stage.HasValue && saved.Info.StageIndex != stage.Value)) continue;
                KeepNewest(ref latest, saved);
            }

            if (latest == null)
            {
                if (hasFiles) throw new InvalidDataException("自动存档无法读取。");
                throw new FileNotFoundException("没有可用的自动存档。");
            }
            info = latest.Info;
            return latest.Save;
        }

        static void KeepNewest(ref SavedCheckpoint latest, SavedCheckpoint candidate)
        {
            if (latest == null || candidate.Info.SavedUtc > latest.Info.SavedUtc ||
                (candidate.Info.SavedUtc == latest.Info.SavedUtc && latest.Info.Backup && !candidate.Info.Backup))
                latest = candidate;
        }

        static bool IsCheckpointFile(FileInfo file, int? stage)
        {
            return (file.Extension == ".xml" || file.Extension == ".bak") &&
                (!stage.HasValue || file.Name.StartsWith(CheckpointPrefix(stage.Value), StringComparison.Ordinal));
        }

        public List<Guid> ListCheckpointCampaigns(int stage)
        {
            var latestByCampaign = new Dictionary<Guid, DateTime>();
            if (Directory.Exists(HistoryDirectory))
            {
                foreach (DirectoryInfo folder in new DirectoryInfo(HistoryDirectory).EnumerateDirectories())
                {
                    Guid campaign;
                    if (!Guid.TryParseExact(folder.Name, "N", out campaign)) continue;
                    DateTime latest = folder.EnumerateFiles(CheckpointPrefix(stage) + "*")
                        .Where(file => IsCheckpointFile(file, stage))
                        .Select(file => file.LastWriteTimeUtc)
                        .DefaultIfEmpty()
                        .Max();
                    if (latest != default(DateTime)) latestByCampaign[campaign] = latest;
                }
            }

            string[] legacy = LegacyAutomaticPaths();
            for (int i = 0; i < legacy.Length; i++)
            {
                SavedCheckpoint checkpoint = ReadAutomaticFile(legacy[i], i % 2 == 1, settlement: true);
                if (checkpoint == null || checkpoint.Info.StageIndex != stage) continue;
                Guid campaign = checkpoint.Save.CampaignId;
                DateTime latest;
                if (!latestByCampaign.TryGetValue(campaign, out latest) || latest < checkpoint.Info.SavedUtc)
                    latestByCampaign[campaign] = checkpoint.Info.SavedUtc;
            }
            return latestByCampaign.OrderByDescending(entry => entry.Value).Select(entry => entry.Key).ToList();
        }

        public List<SavedCheckpoint> ListCheckpoints(Guid campaignId, int stage = 0)
        {
            var byWave = new SavedCheckpoint[Battlefield.Stages[stage].Waves + 1];
            for (int wave = 0; wave < byWave.Length; wave++)
            {
                SavedCheckpoint checkpoint = ReadAutomaticFile(CheckpointPath(campaignId, stage, wave, ".xml"), false, settlement: true)
                    ?? ReadAutomaticFile(CheckpointPath(campaignId, stage, wave, ".bak"), true, settlement: true);
                if (checkpoint != null && checkpoint.Save.CampaignId == campaignId && checkpoint.Info.StageIndex == stage && checkpoint.Info.Wave == wave)
                    byWave[wave] = checkpoint;
            }

            string[] previousPaths = LegacyAutomaticPaths();
            for (int i = 0; i < previousPaths.Length; i++)
            {
                SavedCheckpoint previous = ReadAutomaticFile(previousPaths[i], i % 2 == 1, settlement: true);
                if (previous == null || previous.Save.CampaignId != campaignId || previous.Info.StageIndex != stage) continue;
                int wave = previous.Info.Wave;
                if (byWave[wave] == null || byWave[wave].Info.SavedUtc < previous.Info.SavedUtc)
                    byWave[wave] = previous;
            }
            return byWave.Where(checkpoint => checkpoint != null).ToList();
        }

        SavedCheckpoint ReadAutomaticFile(string path, bool backup, bool settlement = false)
        {
            if (!File.Exists(path)) return null;
            try
            {
                CampaignSave save = ReadFile(path);
                if (settlement)
                {
                    SavedBattle battle = save.Battle;
                    // Older versions also had separate named opening and settlement files.
                    string name = Path.GetFileNameWithoutExtension(path);
                    bool legacyOpening = name == "自动存档-开局" && battle.Wave == 0;
                    bool legacyWave = name == "自动存档-波次" && battle.Wave > 0;
                    bool oldSettlement = save.CampaignId == Guid.Empty && battle.Phase == Phase.Ready &&
                        battle.Wave > 0 && battle.Countdown == Battle.WaveBreakSeconds;
                    bool skirmishObjective = Battlefield.IsSkirmishStage(battle.StageIndex) && battle.Phase == Phase.Raid && battle.Wave > 0;
                    if ((!save.WaveCheckpoint && !legacyOpening && !legacyWave && !oldSettlement) ||
                        (battle.Phase != Phase.Ready && battle.Phase != Phase.Won && !skirmishObjective)) return null;
                }
                return new SavedCheckpoint { Save = save, Info = Describe(save, path, backup, false) };
            }
            catch (Exception error)
            {
                if (!IsSaveError(error)) throw;
                return null;
            }
        }

        CampaignSave ReadCandidates(string[] candidates, out SaveSlotInfo info)
        {
            info = new SaveSlotInfo();
            Exception failure = null;
            for (int i = 0; i < candidates.Length; i++)
            {
                string path = candidates[i];
                if (!File.Exists(path)) continue;
                try
                {
                    CampaignSave save = ReadFile(path);
                    info = Describe(save, path, i % 2 == 1, i >= 2);
                    return save;
                }
                catch (Exception error)
                {
                    if (!IsSaveError(error)) throw;
                    if (failure == null) failure = error;
                }
            }
            if (failure != null) throw new InvalidDataException("该档位无法读取。", failure);
            throw new FileNotFoundException("该档位没有存档。");
        }

        static SaveSlotInfo Describe(CampaignSave save, string path, bool backup, bool legacy)
        {
            return new SaveSlotInfo
            {
                State = SaveSlotState.Ready, Wave = save.Battle.Wave, StageIndex = save.Battle.StageIndex, Age = save.Battle.Age, Phase = save.Battle.Phase,
                CampaignId = save.CampaignId,
                ArenaOpponents = save.Battle.Arena == null ? 0 : save.Battle.Arena.Settings.HostileAiCount,
                SavedUtc = save.SavedUtc == default(DateTime) ? File.GetLastWriteTimeUtc(path) : save.SavedUtc.ToUniversalTime(),
                Backup = backup, Legacy = legacy
            };
        }

        CampaignSave ReadFile(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            {
                if (stream.Length == 0 || stream.Length > ByteLimit) throw new InvalidDataException("存档大小无效。");
                var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = ByteLimit };
                using (var reader = XmlReader.Create(stream, settings))
                {
                    var save = serializer.ReadObject(reader) as CampaignSave;
                    Check(save);
                    return save;
                }
            }
        }

        static void Check(CampaignSave save)
        {
            if (save == null || save.Version != 1 || save.Battle == null || save.Squads == null || save.Squads.Length != 10 ||
                save.SquadAssignedAt == null || save.SquadAssignedAt.Length != 10 || !ValidPoint(save.Camera) || !Finite(save.CameraZoom))
                throw new InvalidDataException("存档格式无效或版本不受支持。");

            SavedBattle state = save.Battle;
            if (state.StageIndex < 0 || state.StageIndex >= Battlefield.Stages.Length) throw new InvalidDataException("关卡无效。");
            int finalWave = Battlefield.Stages[state.StageIndex].Waves;
            if (state.Units == null || state.Buildings == null || state.Deposits == null || state.Construction == null ||
                state.GroundEquipment == null || state.Effects == null || state.Log == null || state.Reinforcements == null ||
                state.Bank == null || state.Bank.Length != 3 || state.Technologies == null ||
                (state.Technologies.Length != Battle.LegacyTechnologyCount && state.Technologies.Length != Battle.TechnologyCount) ||
                state.Hall == null || state.Hall.Enemy || state.Hall.Type != BuildingType.Hall || !state.Buildings.Contains(state.Hall) ||
                (state.Arena == null && !state.Hall.Alive) ||
                state.Wave < 0 || state.Wave > finalWave ||
                (state.Phase != Phase.Ready && state.Phase != Phase.Raid &&
                    !(state.Phase == Phase.Won && state.Wave == finalWave && state.Reinforcements.Length == 0)) ||
                !Finite(state.Elapsed) || state.Elapsed < 0 || !Finite(state.Countdown) || !Finite(state.SpawnClock) ||
                state.RandomDraws < 0 || state.RandomDraws > 1000000)
                throw new InvalidDataException("战役状态不完整。");

            RivalBase rival = state.Rival;
            if (state.Arena != null)
            {
                if (!Battlefield.IsSkirmishStage(state.StageIndex) || rival != null || !ValidArena(state))
                    throw new InvalidDataException("多阵营对抗存档无效。");
            }
            else if (Battlefield.IsSkirmishStage(state.StageIndex))
            {
                if (!ValidRival(state, rival, 1) || rival.Headquarters.Alive == (state.Phase == Phase.Won))
                    throw new InvalidDataException("对抗存档无效。");
            }
            else if (rival != null) throw new InvalidDataException("本关没有敌军基地。");

            WaveBattleReport report = state.WaveSevenReport;
            if (report != null && (state.StageIndex != 0 || state.Wave < Battle.ReportedWave || report.HallDamage == null ||
                report.HallDamage.Length != Battle.Entrances.Length + 1 || !Finite(report.Started) || !Finite(report.Duration)))
                throw new InvalidDataException("第七波战报无效。");

            foreach (Unit unit in state.Units)
                if (unit == null || !ValidFactionSide(state, unit.Enemy, unit.FactionSide) ||
                    !ValidPoint(unit.Pos) || !ValidPoint(unit.TargetPoint) || !ValidPoint(unit.Anchor) ||
                    ((unit.Job == Job.Gather || unit.Job == Job.Replant) && !(unit.Target is Deposit)) ||
                    (unit.Job == Job.Repair && (unit.Role != Role.Engineer || !(unit.Target is Building) ||
                        !state.Buildings.Contains((Building)unit.Target))))
                    throw new InvalidDataException("单位状态无效。");
            foreach (Building building in state.Buildings)
            {
                if (building == null || !ValidFactionSide(state, building.Enemy, building.FactionSide) ||
                    building.Training == null || !ValidPoint(building.Pos) || !Finite(building.Radius) ||
                    (building.Rally.HasValue && !ValidPoint(building.Rally.Value))) throw new InvalidDataException("建筑状态无效。");
                foreach (TrainingOrder item in building.Training)
                    if (item == null || !Finite(item.Elapsed) || !Battle.UsesTrainingQueue(item.Role) || Battle.RecruitAt(item.Role) != building.Type)
                        throw new InvalidDataException("训练队列无效。");
            }
            foreach (ConstructionOrder item in state.Construction)
                if (item == null || !Finite(item.Progress)) throw new InvalidDataException("建造队列无效。");
            foreach (Deposit deposit in state.Deposits)
                if (deposit == null || !ValidPoint(deposit.Pos) || !Finite(deposit.Radius)) throw new InvalidDataException("资源点无效。");
            foreach (Equipment item in state.GroundEquipment)
                if (item == null || !ValidPoint(item.Pos)) throw new InvalidDataException("地面装备无效。");
        }

        static bool ValidPoint(PointF point) { return Finite(point.X) && Finite(point.Y); }
        static bool ValidArena(SavedBattle state)
        {
            ArenaMatch arena = state.Arena;
            ArenaSettings settings = arena.Settings;
            if (settings == null || settings.Player < 0 || settings.Player >= ArenaSettings.Slots ||
                settings.Opponents == null || settings.Opponents.Length != ArenaSettings.Slots ||
                settings.Opponents[settings.Player] != AiDifficulty.Off ||
                (settings.Teams != null && (settings.Teams.Length != ArenaSettings.Slots ||
                    Array.Exists(settings.Teams, team => team < 0 || team >= ArenaSettings.TeamNames.Length))) ||
                settings.HostileAiCount == 0 || arena.PlayerEliminated == state.Hall.Alive ||
                arena.Rivals == null || arena.Rivals.Length != ArenaSettings.Slots || state.Reinforcements.Length != 0) return false;

            int hostileAlive = 0;
            bool teamAlive = state.Hall.Alive;
            for (int slot = 0; slot < ArenaSettings.Slots; slot++)
            {
                AiDifficulty level = settings.Opponents[slot];
                RivalBase opponent = arena.Rivals[slot];
                if (level == AiDifficulty.Off)
                {
                    if (opponent != null) return false;
                    continue;
                }
                if (level < AiDifficulty.Easy || level > AiDifficulty.Hard || !ValidRival(state, opponent, slot + 1) ||
                    opponent.Eliminated == opponent.Headquarters.Alive) return false;
                if (!opponent.Headquarters.Alive) continue;
                if (settings.AreHostile(settings.Player, slot)) hostileAlive++;
                else teamAlive = true;
            }
            return teamAlive && (state.Phase == Phase.Won ? hostileAlive == 0 :
                hostileAlive > 0 && state.Wave == settings.HostileAiCount - hostileAlive);
        }

        static bool ValidFactionSide(SavedBattle state, bool enemy, int side)
        {
            if (!enemy || state.Arena == null) return side == 0;
            return side > 0 && side <= ArenaSettings.Slots && state.Arena.Rivals[side - 1] != null;
        }

        static bool ValidRival(SavedBattle state, RivalBase rival, int side)
        {
            return rival != null && ValidRivalBuilding(state, rival.Headquarters, BuildingType.Hall, side) &&
                ValidRivalBuilding(state, rival.Warehouse, BuildingType.Warehouse, side) &&
                ValidRivalBuilding(state, rival.Barracks, BuildingType.Barracks, side) && Finite(rival.Supply) &&
                Finite(rival.NextTraining) && Finite(rival.NextRaid) && Finite(rival.NextDefenseCheck) && rival.Raids >= 0 && rival.Recruited >= 0;
        }

        static bool ValidRivalBuilding(SavedBattle state, Building building, BuildingType type, int side)
        {
            return building != null && building.Side == side && building.Type == type && state.Buildings.Contains(building);
        }
        static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }

        public static bool IsSaveError(Exception error)
        {
            return error is IOException || error is UnauthorizedAccessException || error is SecurityException ||
                error is InvalidDataException || error is SerializationException || error is XmlException;
        }
    }

    partial class Battle
    {
        public SavedBattle Capture()
        {
            return new SavedBattle
            {
                Units = Units, Buildings = Buildings, Deposits = Deposits, Construction = Construction, GroundEquipment = GroundEquipment,
                Effects = Effects, Log = Log, Hall = Hall, Reinforcements = reinforcements.ToArray(), Technologies = technologies, Bank = Bank,
                Phase = Phase, Age = Age, Researching = Researching, Elapsed = Elapsed, Countdown = Countdown, SpawnClock = spawnClock,
                ResearchProgress = ResearchProgress, NoticeTime = NoticeTime, Notice = Notice, Wave = Wave, Gathered = Gathered,
                Built = Built, Recovered = Recovered, Defeated = Defeated, LostUnits = LostUnits, FarmFood = FarmFood, Equipped = Equipped,
                Spawned = spawned, Serial = serial, RandomDraws = randomDraws, WaveSevenReport = WaveSevenReport, MapRevision = MapRevision,
                StageIndex = StageIndex, Rival = Rival, Arena = Arena
            };
        }

        public Battle(SavedBattle saved)
        {
            StageIndex = saved.StageIndex;
            Rival = saved.Rival;
            Arena = saved.Arena;
            Units.AddRange(saved.Units);
            Buildings.AddRange(saved.Buildings);
            Deposits.AddRange(saved.Deposits);
            if (StageIndex == 0 && saved.MapRevision < MapRevision) AddOuterDeposits();
            Construction.AddRange(saved.Construction);
            GroundEquipment.AddRange(saved.GroundEquipment);
            Effects.AddRange(saved.Effects);
            Log.AddRange(saved.Log);
            Hall = saved.Hall;
            foreach (Role role in saved.Reinforcements) reinforcements.Enqueue(role);
            Array.Copy(saved.Technologies, technologies, saved.Technologies.Length);
            Array.Copy(saved.Bank, Bank, Bank.Length);
            Phase = saved.Phase;
            Age = saved.Age;
            Researching = saved.Researching;
            ResearchProgress = saved.ResearchProgress;
            Elapsed = saved.Elapsed;
            Countdown = saved.Countdown;
            NoticeTime = saved.NoticeTime;
            Notice = saved.Notice ?? "";
            Wave = saved.Wave;
            Gathered = saved.Gathered;
            Built = saved.Built;
            Recovered = saved.Recovered;
            Defeated = saved.Defeated;
            LostUnits = saved.LostUnits;
            FarmFood = saved.FarmFood;
            Equipped = saved.Equipped;
            WaveSevenReport = saved.WaveSevenReport;
            if (StageIndex == 0 && Wave == ReportedWave && Phase == Phase.Raid && WaveSevenReport == null)
                WaveSevenReport = new WaveBattleReport(this, true);
            spawnClock = saved.SpawnClock;
            spawned = saved.Spawned;
            serial = saved.Serial;
            for (int i = 0; i < saved.RandomDraws; i++) SampleRandom();
            RebuildNav();
        }
    }
}
