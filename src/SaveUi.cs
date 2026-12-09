using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace Qingxi
{
    sealed partial class GameForm
    {
        static readonly RectangleF MenuNew = new RectangleF(484, 554, 141, 59), MenuSavedGuide = new RectangleF(638, 554, 141, 59);
        static readonly RectangleF PauseSave = new RectangleF(466, 490, 247, 39), PauseLoad = new RectangleF(727, 490, 247, 39);
        static readonly RectangleF PickerBack = new RectangleF(454, 621, 143, 45), PickerConfirm = new RectangleF(611, 621, 375, 45);
        const int DefeatColumns = 3, DefeatRowHeight = 68;
        enum SavePicker { None, Save, Load }
        readonly SaveStore saves;
        SaveSlotInfo[] slotInfo = new SaveSlotInfo[SaveStore.SlotCount];
        int titleSlot = -1, pickerSlot;
        SavePicker savePicker;
        bool saveStatusError;
        string saveStatus = "";
        Guid campaignId;
        readonly List<SavedCheckpoint> defeatCheckpoints = new List<SavedCheckpoint>();
        int defeatSelection = -1;

        bool CanSaveCampaign { get { return !menu && battle != null && !Finished; } }
        bool ShouldSaveOnExit { get { return CanSaveCampaign && battle.Elapsed > 0; } }

        bool HasSlotFiles
        {
            get
            {
                foreach (SaveSlotInfo info in slotInfo) if (info.State != SaveSlotState.Empty) return true;
                return false;
            }
        }

        bool CanReadSlot(int index) { return index >= 0 && index < slotInfo.Length && slotInfo[index].State == SaveSlotState.Ready; }

        int LatestSlot()
        {
            int latest = -1;
            for (int i = 0; i < slotInfo.Length; i++)
                if (CanReadSlot(i) && (latest < 0 || slotInfo[i].SavedUtc > slotInfo[latest].SavedUtc)) latest = i;
            return latest;
        }

        void RefreshSlots()
        {
            slotInfo = saves.ListSlots();
            titleSlot = LatestSlot();
        }

        CampaignSave CaptureCampaign()
        {
            var groups = new List<Unit>[squads.Length];
            for (int i = 0; i < groups.Length; i++)
                if (squads[i] != null) groups[i] = squads[i].FindAll(u => !u.Dead);

            return new CampaignSave
            {
                CampaignId = campaignId, Battle = battle.Capture(), Squads = groups, SquadAssignedAt = squadAssignedAt, SquadAssignment = squadAssignment,
                ActiveSquad = activeSquad, SeenChapter = seenChapter, StoryOpen = storyOpen, WaveReportOpen = waveReportOpen, CommandTab = (int)commandTab,
                Camera = camera, CameraZoom = zoom, Selection = selected, SelectedBuilding = selectedBuilding, FocusedBarracks = focusedBarracks,
                FocusedClinic = focusedClinic, TrainingQueueType = trainingQueueType,
                SelectedDeposit = selectedDeposit, Inspected = inspected, Placement = placement
            };
        }

        void StartCampaign() { StartStage(0); }

        void StartStage(int stage, ArenaSettings settings = null)
        {
            if (!CanEnterStage(stage)) return;
            ResetBattle(stage, settings);
            SaveAutomaticCheckpoint();
        }

        void RestartCurrentStage()
        {
            StartStage(battle.StageIndex, battle.Arena == null ? null : battle.Arena.Settings);
        }

        void SaveAutomaticCheckpoint()
        {
            if (battle.Phase == Phase.Won && !battle.IsSkirmish) RememberStageProgress(battle.StageIndex + 1);
            if (!SaveCurrent(SaveSlot.Automatic, waveCheckpoint: true)) return;
            saveStatus = "";
            saveStatusError = false;
            if (!Finished)
                battle.Alert(battle.Wave == 0 ? "开局进度已自动保存" : battle.Notice + " · 已自动保存");
        }

        bool SaveCurrent(SaveSlot slot, bool waveCheckpoint = false)
        {
            bool victoryCheckpoint = waveCheckpoint && slot == SaveSlot.Automatic && !menu && battle != null && battle.Phase == Phase.Won;
            if (!CanSaveCampaign && !victoryCheckpoint) return false;
            try
            {
                slotInfo[(int)slot] = saves.Write(slot, CaptureCampaign(), waveCheckpoint);
                return true;
            }
            catch (Exception error)
            {
                if (!SaveStore.IsSaveError(error)) throw;
                Debug.WriteLine(error);
                ShowSaveStatus("存档失败，请检查游戏目录是否可写。", true);
                return false;
            }
        }

        bool LoadCampaign(SaveSlot slot, bool pauseAfterLoad)
        {
            CampaignSave save;
            SaveSlotInfo info;
            try { save = saves.Read(slot, out info); }
            catch (Exception error)
            {
                if (!SaveStore.IsSaveError(error)) throw;
                Debug.WriteLine(error);
                RefreshSlots();
                ShowSaveStatus("无法读取" + SaveStore.SlotName(slot) + "。", true);
                return false;
            }

            RestoreCampaign(save, pauseAfterLoad);
            slotInfo[(int)slot] = info;
            ShowSaveStatus(info.Backup ? "已读取" + SaveStore.SlotName(slot) + "的上一份备份。" : "已读取" + SaveStore.SlotName(slot) + "。", false);
            return true;
        }

        void FindDefeatCheckpoints()
        {
            defeatCheckpoints.Clear();
            defeatCheckpoints.AddRange(saves.ListCheckpoints(campaignId, battle.StageIndex));
            int latestSafePoint = battle.IsSkirmish ? battle.Wave : battle.Wave - 1;
            defeatSelection = defeatCheckpoints.FindLastIndex(checkpoint => checkpoint.Info.Wave <= latestSafePoint);
            if (defeatSelection < 0 && defeatCheckpoints.Count > 0) defeatSelection = 0;
        }

        void ContinueFromCheckpoint()
        {
            if (defeatSelection < 0 || defeatSelection >= defeatCheckpoints.Count) return;
            RestoreCheckpoint(defeatCheckpoints[defeatSelection]);
        }

        void RestoreCheckpoint(SavedCheckpoint checkpoint)
        {
            RestoreCampaign(checkpoint.Save, false);
            if (battle.Wave == 0) storyOpen = false;
            ShowSaveStatus(battle.IsSkirmish ? "已恢复「" + CheckpointName(checkpoint.Info) + "」进度。" :
                battle.Wave == 0 ? "已回到首波备战起点。" : "已恢复第 " + battle.Wave + " 波结算进度。", false);
        }

        static string CheckpointName(SaveSlotInfo info)
        {
            if (info.Wave == 0) return "开局备战";
            if (info.ArenaOpponents > 0)
                return info.Phase == Phase.Won ? "已淘汰全部对手" : "已淘汰 " + info.Wave + " / " + info.ArenaOpponents + " 个阵营";
            if (Battlefield.IsSkirmishStage(info.StageIndex))
                return info.Phase == Phase.Won ? "攻破指挥所" : "攻破 " + info.Wave + " 处据点";
            return "第 " + info.Wave + " 波结算" + (info.Phase == Phase.Won ? " · 通关" : "");
        }

        int DefeatRows { get { return Math.Max(1, (defeatCheckpoints.Count + DefeatColumns - 1) / DefeatColumns); } }

        RectangleF DefeatPanel
        {
            get
            {
                int height = 369 + DefeatRows * DefeatRowHeight;
                return new RectangleF(292, (ViewHeight - height) / 2f, 856, height);
            }
        }

        RectangleF DefeatCheckpointBox(int index)
        {
            return new RectangleF(332 + index % DefeatColumns * 264, DefeatPanel.Y + 220 + index / DefeatColumns * DefeatRowHeight, 248, 58);
        }

        RectangleF DefeatContinueBox
        {
            get { return new RectangleF(332, DefeatPanel.Y + 232 + DefeatRows * DefeatRowHeight, 776, 49); }
        }

        RectangleF DefeatFooterBox(int index)
        {
            return new RectangleF(332 + index * 264, DefeatContinueBox.Y + 65, 248, 43);
        }

        void DrawDefeatOverlay(Graphics g)
        {
            RectangleF panel = DefeatPanel;
            Art.Rect(g, Art.A(193, Art.Ink), 0, 0, ViewWidth, ViewHeight);
            Art.Plaque(g, panel.X, panel.Y, panel.Width, panel.Height, Art.Panel, Art.C(0x6f765e));
            Brand(g, 694, panel.Y + 17, 52);
            CenterText(g, battle.Arena == null ? "议事堂失守" : "队伍战败", 720, panel.Y + 77, 39, Art.Paper, true);
            CenterText(g, "击退敌军  " + battle.Defeated + "      治疗归队  " + battle.Recovered + "      未能获救  " + battle.LostUnits,
                720, panel.Y + 138, 16, Art.Amber, true);
            Label(g, "选择继续位置", 332, panel.Y + 183, 17, Art.Paper, true);
            if (defeatCheckpoints.Count == 0)
                Label(g, "本局没有可用的自动存档。", 332, panel.Y + 236, 15, Art.Muted);

            for (int i = 0; i < defeatCheckpoints.Count; i++)
            {
                RectangleF box = DefeatCheckpointBox(i);
                SaveSlotInfo info = defeatCheckpoints[i].Info;
                bool chosen = i == defeatSelection;
                Color edge = chosen ? Art.Amber : box.Contains(mouse) ? Art.Jade : Art.Edge;
                Art.Plaque(g, box.X, box.Y, box.Width, box.Height, Art.C(chosen ? 0x344137 : 0x1a2c27), edge);
                string title = CheckpointName(info);
                Label(g, title, box.X + 13, box.Y + 7, 16, chosen ? Art.Amber : Art.Paper, true);
                string details = Battle.EraName(info.Age) + "  ·  " + info.SavedUtc.ToLocalTime().ToString("MM-dd HH:mm");
                if (info.Backup) details += "  ·  备份";
                Label(g, details, box.X + 13, box.Y + 33, 13, Art.Muted);
            }

            Button(g, DefeatContinueBox, "继续所选进度", true, defeatSelection >= 0);
            Button(g, DefeatFooterBox(0), "重开本局", false);
            Button(g, DefeatFooterBox(1), "操作指南", false);
            Button(g, DefeatFooterBox(2), "返回标题", false);
        }

        void ClickDefeatOverlay()
        {
            for (int i = 0; i < defeatCheckpoints.Count; i++)
                if (DefeatCheckpointBox(i).Contains(mouse))
                {
                    defeatSelection = i;
                    return;
                }
            if (DefeatContinueBox.Contains(mouse)) ContinueFromCheckpoint();
            else if (DefeatFooterBox(0).Contains(mouse)) RestartCurrentStage();
            else if (DefeatFooterBox(1).Contains(mouse)) guide = true;
            else if (DefeatFooterBox(2).Contains(mouse)) OpenMenu();
        }

        void PressDefeatKey(Keys key)
        {
            switch (key)
            {
                case Keys.Enter: ContinueFromCheckpoint(); break;
                case Keys.R: RestartCurrentStage(); break;
                case Keys.Escape: OpenMenu(); break;
                case Keys.Left: MoveDefeatSelection(-1); break;
                case Keys.Right: MoveDefeatSelection(1); break;
                case Keys.Up: MoveDefeatSelection(-DefeatColumns); break;
                case Keys.Down: MoveDefeatSelection(DefeatColumns); break;
            }
        }

        void MoveDefeatSelection(int steps)
        {
            if (defeatCheckpoints.Count == 0) return;
            defeatSelection = Math.Max(0, Math.Min(defeatCheckpoints.Count - 1, defeatSelection + steps));
            Invalidate();
        }

        void RestoreCampaign(CampaignSave save, bool pauseAfterLoad)
        {
            battle = new Battle(save.Battle);
            UpdateTerrain();
            if (!battle.IsSkirmish) RememberStageProgress(battle.StageIndex + (battle.Phase == Phase.Won ? 1 : 0));
            campaignId = save.CampaignId;
            defeatCheckpoints.Clear();
            menu = false;
            guide = false;
            savePicker = SavePicker.None;
            CloseStagePicker();
            storyOpen = save.StoryOpen && !Finished;
            waveReportOpen = save.WaveReportOpen && HasWaveReport;
            paused = pauseAfterLoad && !storyOpen && !waveReportOpen && !Finished;
            seenChapter = Math.Max(0, Math.Min(save.SeenChapter, battle.Chapter));
            commandTab = save.CommandTab >= 0 && save.CommandTab < TabNames.Length ? (CommandTab)save.CommandTab : CommandTab.Build;
            dragging = false;
            ClearPan();
            ClearSelection();
            zoom = ClampZoom(save.CameraZoom > 0 ? save.CameraZoom : 1);
            MoveCamera(save.Camera.X, save.Camera.Y);
            simulationDebt = 0;
            motionBlend = 1;
            lastTick = watch.ElapsedTicks;
            viewTime = battle.Elapsed;
            lastRecall = -1;
            lastRecallTime = 0;

            Array.Copy(save.SquadAssignedAt, squadAssignedAt, squadAssignedAt.Length);
            squadAssignment = save.SquadAssignment;
            for (int i = 0; i < squads.Length; i++)
                squads[i] = save.Squads[i] == null ? null : save.Squads[i].FindAll(u => u != null && !u.Dead && battle.Units.Contains(u));
            if (save.Selection != null) selected.AddRange(save.Selection.FindAll(u => u != null && u.Active && !u.Enemy && battle.Units.Contains(u)));
            if (save.ActiveSquad >= 0 && save.ActiveSquad < squads.Length && squads[save.ActiveSquad] != null && squads[save.ActiveSquad].Count > 0)
                activeSquad = save.ActiveSquad;
            selectedBuilding = ExistingBuilding(save.SelectedBuilding);
            focusedBarracks = ExistingBuilding(save.FocusedBarracks);
            focusedClinic = ExistingBuilding(save.FocusedClinic);
            trainingQueueType = save.TrainingQueueType == BuildingType.Clinic ||
                (!save.TrainingQueueType.HasValue && selectedBuilding != null && selectedBuilding.Type == BuildingType.Clinic)
                ? BuildingType.Clinic : BuildingType.Barracks;
            selectedDeposit = battle.Deposits.Contains(save.SelectedDeposit) ? save.SelectedDeposit : null;
            inspected = battle.Units.Contains(save.Inspected) ? save.Inspected : null;
            placement = save.Placement != null && save.Placement.Ready && battle.Construction.Contains(save.Placement) ? save.Placement : null;
        }

        Building ExistingBuilding(Building building)
        {
            return building != null && building.Alive && battle.Buildings.Contains(building) ? building : null;
        }

        void ShowSaveStatus(string message, bool error)
        {
            saveStatus = message;
            saveStatusError = error;
            if (!menu && !paused && savePicker == SavePicker.None && battle != null) battle.Alert(message);
            Invalidate();
        }

        void SaveAndReturn()
        {
            if (ShouldSaveOnExit)
            {
                if (!SaveCurrent(SaveSlot.Automatic)) return;
                ShowSaveStatus("自动存档已更新。", false);
            }
            OpenMenu();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.Cancel || !ShouldSaveOnExit || SaveCurrent(SaveSlot.Automatic)) return;
            if (e.CloseReason == CloseReason.WindowsShutDown) return;
            e.Cancel = MessageBox.Show(this, "当前进度未能写入存档。仍要退出这一局吗？", "存档失败",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes;
        }

        void DrawTitleActions(Graphics g)
        {
            bool hasFiles = HasSlotFiles;
            Button(g, Begin, hasFiles ? "继续所选存档  ›" : "开始守夜  ›", true, !hasFiles || CanReadSlot(titleSlot));
            Button(g, MenuStages, "关卡选择", false);
            Button(g, MenuSkirmish, "攻防对抗  ›", false);
            if (hasFiles) Button(g, MenuNew, "新战役", false);
            Button(g, hasFiles ? MenuSavedGuide : Guide, "操作指南", false);
            if (saveStatus.Length > 0) Label(g, saveStatus, 81, 633, 14, saveStatusError ? Art.Red : Art.Paper);

            Art.Plaque(g, 830, 363, 538, 377, Art.A(242, Art.Panel), Art.C(0x737e67));
            Label(g, "战役存档", 854, 381, 22, Art.Paper, true, true);
            for (int i = 0; i < slotInfo.Length; i++) DrawSlot(g, TitleSlotBox(i), i, i == titleSlot, false);
            Label(g, hasFiles ? "选中档位后继续，也可双击可用档位。" : "存档后将在此显示波次、时代和时间。", 854, 704, 12, Art.Muted);
        }

        static RectangleF TitleSlotBox(int index) { return new RectangleF(854, 422 + index * 68, 490, 59); }
        static RectangleF PickerSlotBox(int index) { return new RectangleF(454, 278 + index * 68, 532, 59); }

        void DrawSlot(Graphics g, RectangleF box, int index, bool selectedSlot, bool untouched)
        {
            SaveSlotInfo info = slotInfo[index];
            bool available = info.State == SaveSlotState.Ready && !untouched;
            Color accent = selectedSlot ? Art.Amber : box.Contains(mouse) && !untouched ? Art.Jade : Art.Edge;
            Art.Plaque(g, box.X, box.Y, box.Width, box.Height, selectedSlot ? Art.C(0x344137) : Art.C(0x1a2c27), accent);
            string label = SaveStore.SlotName((SaveSlot)index);
            if (available && info.Backup) label += " · 备份";
            if (available && info.Legacy) label += " · 旧版";
            Label(g, label, box.X + 13, box.Y + 7, 14, untouched ? Art.Muted : selectedSlot ? Art.Amber : Art.Paper, true);
            if (!available)
            {
                string hint = untouched ? "单独由游戏自动保存" : info.State == SaveSlotState.Damaged ? "存档不可读取" : "空档位";
                Label(g, hint, box.X + 13, box.Y + 33, 12, !untouched && info.State == SaveSlotState.Damaged ? Art.Red : Art.Muted);
                return;
            }

            string progress;
            bool skirmish = Battlefield.IsSkirmishStage(info.StageIndex);
            if (skirmish)
                progress = info.Wave > 0 ? CheckpointName(info) : info.Phase == Phase.Ready ? "开局备战" : "交战中";
            else if (info.Phase == Phase.Won) progress = "第 " + info.Wave + " 波 · 已通关";
            else if (info.Phase == Phase.Raid) progress = "第 " + info.Wave + " 波 · 交战中";
            else if (info.Wave == 0) progress = "第 1 波 · 备战";
            else progress = "第 " + Math.Min(Battlefield.Stages[info.StageIndex].Waves, info.Wave + 1) + " 波 · 备战";
            string location = skirmish ? "对抗 · " + Battlefield.Stages[info.StageIndex].Name : "第 " + (info.StageIndex + 1) + " 关";
            Label(g, location + " · " + progress + "  /  " + Battle.EraName(info.Age), box.X + 13, box.Y + 33, 12, Art.Paper);
            string time = info.SavedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
            Label(g, time, box.Right - 13 - Measure(g, time, 12), box.Y + 33, 12, Art.Muted);
        }

        void ContinueTitle()
        {
            if (!HasSlotFiles) StartCampaign();
            else if (CanReadSlot(titleSlot)) LoadCampaign((SaveSlot)titleSlot, false);
        }

        void ClickTitleActions(bool doubleClick)
        {
            for (int i = 0; i < slotInfo.Length; i++)
                if (TitleSlotBox(i).Contains(mouse))
                {
                    titleSlot = i;
                    if (doubleClick && CanReadSlot(i)) ContinueTitle();
                    return;
                }
            if (Begin.Contains(mouse)) ContinueTitle();
            else if (MenuStages.Contains(mouse)) OpenStagePicker();
            else if (MenuSkirmish.Contains(mouse)) { OpenStagePicker(); ChooseStagePage(true); }
            else if (HasSlotFiles && MenuNew.Contains(mouse)) StartCampaign();
            else if ((HasSlotFiles ? MenuSavedGuide : Guide).Contains(mouse)) guide = true;
        }

        void DrawPauseSaveActions(Graphics g)
        {
            Button(g, PauseSave, "保存战役  F5", false);
            Button(g, PauseLoad, "读取存档  F9", false, HasSlotFiles);
            if (saveStatus.Length > 0) CenterText(g, saveStatus, 720, 662, 13, saveStatusError ? Art.Red : Art.Jade);
        }

        void OpenSavePicker(SavePicker mode)
        {
            int chosen = titleSlot;
            RefreshSlots();
            if (menu && CanReadSlot(chosen)) titleSlot = chosen;
            savePicker = mode;
            CloseStagePicker();
            saveStatus = "";
            dragging = false;
            ClearPan();
            pickerSlot = Math.Max(0, titleSlot);
            if (mode == SavePicker.Save)
            {
                pickerSlot = (int)SaveSlot.Manual1;
                for (int i = pickerSlot; i < slotInfo.Length; i++)
                    if (slotInfo[i].State == SaveSlotState.Empty) { pickerSlot = i; break; }
            }
            Invalidate();
        }

        void DrawSavePicker(Graphics g)
        {
            bool writing = savePicker == SavePicker.Save;
            Art.Rect(g, Art.A(207, Art.Ink), 0, 0, ViewWidth, ViewHeight);
            Art.Plaque(g, 430, 215, 580, 480, Art.Panel, Art.C(0x737e67));
            Label(g, writing ? "保存战役" : "读取战役", 454, 231, 25, Art.Paper, true, true);
            for (int i = 0; i < slotInfo.Length; i++) DrawSlot(g, PickerSlotBox(i), i, i == pickerSlot, writing && i == 0);
            if (saveStatus.Length > 0) Label(g, saveStatus, 455, 574, 13, saveStatusError ? Art.Red : Art.Paper);
            Button(g, PickerBack, "返回", false);
            string slot = SaveStore.SlotName((SaveSlot)pickerSlot);
            string action = writing ? (slotInfo[pickerSlot].State == SaveSlotState.Empty ? "保存到" : "覆盖") + slot : "读取" + slot;
            Button(g, PickerConfirm, action, true, writing || CanReadSlot(pickerSlot));
        }

        void ConfirmPicker()
        {
            SaveSlot slot = (SaveSlot)pickerSlot;
            if (savePicker == SavePicker.Save)
            {
                if (slot == SaveSlot.Automatic || !SaveCurrent(slot)) return;
                savePicker = SavePicker.None;
                ShowSaveStatus("已保存到" + SaveStore.SlotName(slot) + "。", false);
            }
            else if (CanReadSlot(pickerSlot)) LoadCampaign(slot, !menu && paused);
        }

        void ClickSavePicker()
        {
            if (PickerBack.Contains(mouse)) { savePicker = SavePicker.None; return; }
            if (PickerConfirm.Contains(mouse)) { ConfirmPicker(); return; }
            int first = savePicker == SavePicker.Save ? 1 : 0;
            for (int i = first; i < slotInfo.Length; i++) if (PickerSlotBox(i).Contains(mouse)) { pickerSlot = i; return; }
        }

        static int MoveSlot(int index, int direction, int first)
        {
            int count = SaveStore.SlotCount - first;
            return first + (Math.Max(first, index) - first + direction + count) % count;
        }

        void PressPickerKey(Keys key)
        {
            if (key == Keys.Escape) savePicker = SavePicker.None;
            else if (key == Keys.Enter) ConfirmPicker();
            else if (key == Keys.Up || key == Keys.Down) pickerSlot = MoveSlot(pickerSlot, key == Keys.Up ? -1 : 1, savePicker == SavePicker.Save ? 1 : 0);
            Invalidate();
        }
    }
}
