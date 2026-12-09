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
        [DataMember] public bool StoryOpen;
        [DataMember] public List<Unit> Selection;
        [DataMember] public Building SelectedBuilding, FocusedBarracks;
        [DataMember] public Deposit SelectedDeposit;
        [DataMember] public Unit Inspected;
        [DataMember] public ConstructionOrder Placement;
    }

    enum SaveSlot { Automatic, Manual1, Manual2, Manual3 }
    enum SaveSlotState { Empty, Ready, Damaged }

    struct SaveSlotInfo
    {
        public SaveSlotState State;
        public int Wave;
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
        readonly DataContractSerializer serializer = new DataContractSerializer(typeof(CampaignSave),
            new[] { typeof(Unit), typeof(Building), typeof(Deposit), typeof(Equipment) }, 120000, false, true, null);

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

        string CheckpointPath(Guid campaignId, int wave, string extension)
        {
            return Path.Combine(HistoryDirectory, campaignId.ToString("N"), "波次" + wave + extension);
        }

        string[] PreviousAutomaticPaths()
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
            if (slot == SaveSlot.Automatic && !waveCheckpoint) PreserveLegacyCheckpoints();
            save.SavedUtc = DateTime.UtcNow;
            save.WaveCheckpoint = waveCheckpoint;
            if (waveCheckpoint) return WriteCheckpoint(save);
            return WriteSnapshot(save, SlotPath(slot, ".xml"), SlotPath(slot, ".bak"));
        }

        SaveSlotInfo WriteCheckpoint(CampaignSave save)
        {
            return WriteSnapshot(save, CheckpointPath(save.CampaignId, save.Battle.Wave, ".xml"),
                CheckpointPath(save.CampaignId, save.Battle.Wave, ".bak"));
        }

        void PreserveLegacyCheckpoints()
        {
            // The oldest version shared one file pair for exit saves and wave checkpoints.
            foreach (string extension in new[] { ".xml", ".bak" })
            {
                SavedCheckpoint old = ReadCheckpointFile(SlotPath(SaveSlot.Automatic, extension), extension == ".bak");
                if (old == null) continue;
                SavedCheckpoint archived = ReadCheckpointFile(CheckpointPath(old.Save.CampaignId, old.Info.Wave, ".xml"), false);
                if (archived != null && archived.Info.SavedUtc >= old.Info.SavedUtc) continue;
                old.Save.SavedUtc = old.Info.SavedUtc;
                old.Save.WaveCheckpoint = true;
                WriteCheckpoint(old.Save);
            }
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
            if (slot == SaveSlot.Automatic) return ReadAutomatic(out info);
            string main = SlotPath(slot, ".xml"), backup = SlotPath(slot, ".bak");
            string[] candidates = slot == SaveSlot.Manual1
                ? new[] { main, backup, Path.Combine(directory, "战役.xml"), Path.Combine(directory, "战役.bak") }
                : new[] { main, backup };
            return ReadCandidates(candidates, out info);
        }

        CampaignSave ReadAutomatic(out SaveSlotInfo info)
        {
            SavedCheckpoint latest = null;
            bool hasHistory = false;
            if (Directory.Exists(HistoryDirectory))
            {
                var files = new DirectoryInfo(HistoryDirectory).EnumerateDirectories()
                    .SelectMany(folder => folder.EnumerateFiles())
                    .Where(file => file.Extension == ".xml" || file.Extension == ".bak")
                    .OrderByDescending(file => file.LastWriteTimeUtc)
                    .ThenBy(file => file.Extension == ".bak");
                foreach (FileInfo file in files)
                {
                    hasHistory = true;
                    latest = ReadCheckpointFile(file.FullName, file.Extension == ".bak");
                    if (latest != null) break;
                }
            }

            try
            {
                CampaignSave ordinary = ReadCandidates(PreviousAutomaticPaths(), out info, newest: true);
                if (latest == null || info.SavedUtc >= latest.Info.SavedUtc) return ordinary;
            }
            catch (Exception error)
            {
                if (!IsSaveError(error)) throw;
                if (latest == null)
                {
                    if (hasHistory && error is FileNotFoundException) throw new InvalidDataException("自动存档无法读取。", error);
                    throw;
                }
            }
            info = latest.Info;
            return latest.Save;
        }

        public List<SavedCheckpoint> ListCheckpoints(Guid campaignId)
        {
            var byWave = new SavedCheckpoint[Battle.FinalWave + 1];
            for (int wave = 0; wave < byWave.Length; wave++)
            {
                SavedCheckpoint checkpoint = ReadCheckpointFile(CheckpointPath(campaignId, wave, ".xml"), false)
                    ?? ReadCheckpointFile(CheckpointPath(campaignId, wave, ".bak"), true);
                if (checkpoint != null && checkpoint.Save.CampaignId == campaignId && checkpoint.Info.Wave == wave)
                    byWave[wave] = checkpoint;
            }

            string[] previousPaths = PreviousAutomaticPaths();
            for (int i = 0; i < previousPaths.Length; i++)
            {
                SavedCheckpoint previous = ReadCheckpointFile(previousPaths[i], i % 2 == 1);
                if (previous == null || previous.Save.CampaignId != campaignId) continue;
                int wave = previous.Info.Wave;
                if (byWave[wave] == null || byWave[wave].Info.SavedUtc < previous.Info.SavedUtc)
                    byWave[wave] = previous;
            }
            return byWave.Where(checkpoint => checkpoint != null).ToList();
        }

        SavedCheckpoint ReadCheckpointFile(string path, bool backup)
        {
            if (!File.Exists(path)) return null;
            try
            {
                CampaignSave save = ReadFile(path);
                SavedBattle battle = save.Battle;
                // Unmarked old saves qualify only at the instant the preparation countdown resets.
                bool oldSettlement = save.CampaignId == Guid.Empty && battle.Phase == Phase.Ready &&
                    battle.Wave > 0 && battle.Countdown == Battle.WaveBreakSeconds;
                if (!save.WaveCheckpoint && !oldSettlement) return null;
                if (battle.Phase != Phase.Ready && battle.Phase != Phase.Won) return null;
                return new SavedCheckpoint { Save = save, Info = Describe(save, path, backup, false) };
            }
            catch (Exception error)
            {
                if (!IsSaveError(error)) throw;
                return null;
            }
        }

        CampaignSave ReadCandidates(string[] candidates, out SaveSlotInfo info, bool newest = false)
        {
            CampaignSave chosen = null;
            info = new SaveSlotInfo();
            Exception failure = null;
            for (int i = 0; i < candidates.Length; i++)
            {
                string path = candidates[i];
                if (!File.Exists(path)) continue;
                try
                {
                    CampaignSave save = ReadFile(path);
                    SaveSlotInfo candidate = Describe(save, path, i % 2 == 1, !newest && i >= 2);
                    if (chosen == null || candidate.SavedUtc > info.SavedUtc)
                    {
                        chosen = save;
                        info = candidate;
                    }
                    if (!newest) break;
                    if (i % 2 == 0) i++;
                }
                catch (Exception error)
                {
                    if (!IsSaveError(error)) throw;
                    if (failure == null) failure = error;
                }
            }
            if (chosen != null) return chosen;
            if (failure != null) throw new InvalidDataException("该档位无法读取。", failure);
            throw new FileNotFoundException("该档位没有存档。");
        }

        static SaveSlotInfo Describe(CampaignSave save, string path, bool backup, bool legacy)
        {
            return new SaveSlotInfo
            {
                State = SaveSlotState.Ready, Wave = save.Battle.Wave, Age = save.Battle.Age, Phase = save.Battle.Phase,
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
                save.SquadAssignedAt == null || save.SquadAssignedAt.Length != 10 || !ValidPoint(save.Camera))
                throw new InvalidDataException("存档格式无效或版本不受支持。");

            SavedBattle state = save.Battle;
            if (state.Units == null || state.Buildings == null || state.Deposits == null || state.Construction == null ||
                state.GroundEquipment == null || state.Effects == null || state.Log == null || state.Reinforcements == null ||
                state.Bank == null || state.Bank.Length != 3 || state.Technologies == null || state.Technologies.Length != 6 ||
                state.Hall == null || state.Hall.Type != BuildingType.Hall || !state.Hall.Alive || !state.Buildings.Contains(state.Hall) ||
                state.Wave < 0 || state.Wave > Battle.FinalWave ||
                (state.Phase != Phase.Ready && state.Phase != Phase.Raid &&
                    !(state.Phase == Phase.Won && state.Wave == Battle.FinalWave && state.Reinforcements.Length == 0)) ||
                !Finite(state.Elapsed) || state.Elapsed < 0 || !Finite(state.Countdown) || !Finite(state.SpawnClock) ||
                state.RandomDraws < 0 || state.RandomDraws > 1000000)
                throw new InvalidDataException("战役状态不完整。");

            foreach (Unit unit in state.Units)
                if (unit == null || !ValidPoint(unit.Pos) || !ValidPoint(unit.TargetPoint) || !ValidPoint(unit.Anchor) ||
                    ((unit.Job == Job.Gather || unit.Job == Job.Replant) && !(unit.Target is Deposit)))
                    throw new InvalidDataException("单位状态无效。");
            foreach (Building building in state.Buildings)
            {
                if (building == null || building.Training == null || !ValidPoint(building.Pos) || !Finite(building.Radius) ||
                    (building.Rally.HasValue && !ValidPoint(building.Rally.Value))) throw new InvalidDataException("建筑状态无效。");
                foreach (TrainingOrder item in building.Training)
                    if (item == null || !Finite(item.Elapsed)) throw new InvalidDataException("训练队列无效。");
            }
            foreach (ConstructionOrder item in state.Construction)
                if (item == null || !Finite(item.Progress)) throw new InvalidDataException("建造队列无效。");
            foreach (Deposit deposit in state.Deposits)
                if (deposit == null || !ValidPoint(deposit.Pos) || !Finite(deposit.Radius)) throw new InvalidDataException("资源点无效。");
            foreach (Equipment item in state.GroundEquipment)
                if (item == null || !ValidPoint(item.Pos)) throw new InvalidDataException("地面装备无效。");
        }

        static bool ValidPoint(PointF point) { return Finite(point.X) && Finite(point.Y); }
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
                Spawned = spawned, Serial = serial, RandomDraws = randomDraws
            };
        }

        public Battle(SavedBattle saved)
        {
            Units.AddRange(saved.Units);
            Buildings.AddRange(saved.Buildings);
            Deposits.AddRange(saved.Deposits);
            Construction.AddRange(saved.Construction);
            GroundEquipment.AddRange(saved.GroundEquipment);
            Effects.AddRange(saved.Effects);
            Log.AddRange(saved.Log);
            Hall = saved.Hall;
            foreach (Role role in saved.Reinforcements) reinforcements.Enqueue(role);
            Array.Copy(saved.Technologies, technologies, technologies.Length);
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
            spawnClock = saved.SpawnClock;
            spawned = saved.Spawned;
            serial = saved.Serial;
            for (int i = 0; i < saved.RandomDraws; i++) SampleRandom();
            RebuildNav();
        }
    }
}
