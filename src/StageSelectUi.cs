using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Qingxi
{
    sealed partial class GameForm
    {
        static readonly RectangleF MenuStages = new RectangleF(330, 554, 141, 59);
        static readonly RectangleF StageBack = new RectangleF(452, 626, 92, 46);
        static readonly RectangleF StageRestart = new RectangleF(555, 626, 147, 46);
        static readonly RectangleF StageWaves = new RectangleF(712, 626, 158, 46);
        static readonly RectangleF StageContinue = new RectangleF(881, 626, 107, 46);
        SaveSlotInfo[] stageAutomatic;
        bool stagePickerOpen, stageReadFailed;
        int stagesCleared, selectedStage;

        void RefreshStageProgress()
        {
            try { RememberStageProgress(saves.ReadStageProgress(stageAutomatic == null ? slotInfo : slotInfo.Concat(stageAutomatic))); }
            catch (Exception error)
            {
                if (!SaveStore.IsSaveError(error)) throw;
                Debug.WriteLine(error);
            }
        }

        void RememberStageProgress(int cleared)
        {
            if (cleared <= 0) return;
            stagesCleared = Math.Max(stagesCleared, cleared);
            try { saves.RecordStageProgress(stagesCleared); }
            catch (Exception error)
            {
                if (!SaveStore.IsSaveError(error)) throw;
                Debug.WriteLine(error);
            }
        }

        bool CanEnterStage(int index)
        {
            return index >= 0 && index < Battlefield.Stages.Length && index <= stagesCleared;
        }

        void OpenStagePicker()
        {
            CloseStageWavePicker();
            stageAutomatic = saves.ListStageAutomatic();
            RefreshStageProgress();
            stageReadFailed = false;
            selectedStage = Math.Min(stagesCleared, Battlefield.Stages.Length - 1);
            stagePickerOpen = true;
            ClearPan();
            Invalidate();
        }

        void CloseStagePicker()
        {
            stagePickerOpen = false;
            CloseStageWavePicker();
        }

        static RectangleF StageCardBox(int index) { return new RectangleF(452, 281 + index * 90, 536, 76); }

        bool CanContinueStage { get { return CanEnterStage(selectedStage) && stageAutomatic[selectedStage].State == SaveSlotState.Ready; } }

        static string StageAutomaticWave(SaveSlotInfo info)
        {
            if (info.State == SaveSlotState.Empty) return "暂无自动档";
            if (info.State == SaveSlotState.Damaged) return "自动档不可读取";
            if (info.Phase == Phase.Won) return "自动档 · 已通关";
            if (info.Phase == Phase.Raid) return "自动档 · 第 " + info.Wave + " 波交战中";
            return info.Wave == 0 ? "自动档 · 开局备战" : "自动档 · 第 " + (info.Wave + 1) + " 波备战";
        }

        void DrawStagePicker(Graphics g)
        {
            if (stageWavePickerOpen) { DrawStageWavePicker(g); return; }
            Art.Rect(g, Art.A(207, Art.Ink), 0, 0, ViewWidth, ViewHeight);
            Art.Plaque(g, 423, 207, 594, 493, Art.Panel, Art.C(0x737e67));
            Label(g, "关卡选择", 452, 228, 30, Art.Paper, true, true);
            string progress = "已通关 " + stagesCleared + " / " + Battlefield.Stages.Length;
            Label(g, progress, 988 - Measure(g, progress, 15, true), 241, 15, Art.Amber, true);

            for (int i = 0; i < Battlefield.Stages.Length; i++)
            {
                Battlefield field = Battlefield.Stages[i];
                RectangleF box = StageCardBox(i);
                bool completed = i < stagesCleared, unlocked = CanEnterStage(i), active = i == selectedStage;
                Color mark = completed ? Art.Amber : unlocked ? Art.Jade : Art.Muted;
                Color fill = active ? Art.C(0x344137) : box.Contains(mouse) ? Art.PanelLight : Art.C(0x1a2c27);
                Art.Plaque(g, box.X, box.Y, box.Width, box.Height, fill, active ? Art.Amber : Art.Edge);
                Art.Plaque(g, box.X + 14, box.Y + 17, 41, 41, Art.Ink, Art.Edge);
                Art.Icon(g, completed ? "check" : unlocked ? "flag" : "lock", box.X + 21, box.Y + 24, 27, mark);
                Label(g, "第 " + (i + 1) + " 关 · " + field.Name, box.X + 70, box.Y + 12, 20, unlocked ? Art.Paper : Art.Muted, true);
                string description = field.Waves + " 波敌军" + (unlocked ? "   /   " + StageAutomaticWave(stageAutomatic[i]) : "");
                Label(g, description, box.X + 71, box.Y + 47, 13, Art.Muted);
                string status = completed ? "已通关" : unlocked ? "已解锁" : "未解锁";
                Label(g, status, box.Right - 20 - Measure(g, status, 15, true), box.Y + 29, 15, mark, true);
            }

            bool ready = CanEnterStage(selectedStage);
            bool resume = CanContinueStage;
            SaveSlotInfo slot = stageAutomatic[selectedStage];
            string hint;
            if (!ready) hint = "通关第 " + selectedStage + " 关后解锁。";
            else if (stageReadFailed || slot.State == SaveSlotState.Damaged) hint = "本关自动档无法读取。可以从备战重新开始。";
            else if (resume) hint = "最近自动保存于 " + slot.SavedUtc.ToLocalTime().ToString("MM-dd HH:mm") + (slot.Backup ? " · 备份" : "");
            else hint = "本关暂无自动档，可以从备战开始。";
            Label(g, hint, 452, 583, 14, stageReadFailed ? Art.Red : Art.Muted);
            Button(g, StageBack, "返回标题", false);
            Button(g, StageRestart, "从备战重新开始", !resume, ready);
            Button(g, StageWaves, "从指定波次继续", false, ready);
            Button(g, StageContinue, "继续本关", resume, resume);
        }

        void ResumeSelectedStage()
        {
            if (!CanContinueStage) return;
            CampaignSave save;
            SaveSlotInfo info;
            try { save = saves.ReadAutomatic(selectedStage, out info); }
            catch (Exception error)
            {
                if (!SaveStore.IsSaveError(error)) throw;
                Debug.WriteLine(error);
                stageAutomatic = saves.ListStageAutomatic();
                stageReadFailed = true;
                return;
            }
            RestoreCampaign(save, false);
            ShowSaveStatus(info.Backup ? "已从本关自动存档的备份继续。" : "已从本关最近的自动存档继续。", false);
        }

        void OpenSelectedStage()
        {
            if (CanContinueStage) ResumeSelectedStage();
            else StartStage(selectedStage);
        }

        void SelectStage(int index)
        {
            selectedStage = index;
            stageReadFailed = false;
        }

        void ClickStagePicker(bool doubleClick)
        {
            if (stageWavePickerOpen) { ClickStageWavePicker(doubleClick); return; }
            if (StageBack.Contains(mouse)) { CloseStagePicker(); return; }
            if (StageContinue.Contains(mouse)) { ResumeSelectedStage(); return; }
            if (StageWaves.Contains(mouse)) { OpenStageWavePicker(); return; }
            if (StageRestart.Contains(mouse)) { StartStage(selectedStage); return; }
            for (int i = 0; i < Battlefield.Stages.Length; i++)
            {
                if (!StageCardBox(i).Contains(mouse)) continue;
                SelectStage(i);
                if (doubleClick) OpenSelectedStage();
                return;
            }
        }

        void PressStagePickerKey(Keys key)
        {
            if (stageWavePickerOpen) { PressStageWavePickerKey(key); Invalidate(); return; }
            switch (key)
            {
                case Keys.Escape: CloseStagePicker(); break;
                case Keys.W: OpenStageWavePicker(); break;
                case Keys.Up: SelectStage(Math.Max(0, selectedStage - 1)); break;
                case Keys.Down: SelectStage(Math.Min(Battlefield.Stages.Length - 1, selectedStage + 1)); break;
                case Keys.R: StartStage(selectedStage); break;
                case Keys.Enter:
                case Keys.Space: OpenSelectedStage(); break;
            }
            Invalidate();
        }
    }
}
