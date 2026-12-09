using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace Qingxi
{
    sealed partial class GameForm
    {
        const int StageWaveColumns = 3;
        static readonly RectangleF StageWaveNewer = new RectangleF(829, 224, 42, 38);
        static readonly RectangleF StageWaveOlder = new RectangleF(1066, 224, 42, 38);
        static readonly RectangleF StageWaveBack = new RectangleF(332, 627, 177, 48);
        static readonly RectangleF StageWaveContinue = new RectangleF(525, 627, 583, 48);
        readonly List<Guid> stageWaveCampaigns = new List<Guid>();
        readonly List<SavedCheckpoint> stageWaveCheckpoints = new List<SavedCheckpoint>();
        bool stageWavePickerOpen, stageWaveReadFailed;
        int stageWaveRun, stageWaveSelection;

        void OpenStageWavePicker()
        {
            if (!CanEnterStage(selectedStage)) return;
            CloseStageWavePicker();
            stageWavePickerOpen = true;
            try
            {
                stageWaveCampaigns.AddRange(saves.ListCheckpointCampaigns(selectedStage));
                SaveSlotInfo current = stageAutomatic[selectedStage];
                int preferred = current.State == SaveSlotState.Ready ? stageWaveCampaigns.IndexOf(current.CampaignId) : -1;
                SelectStageWaveRun(Math.Max(0, preferred));
            }
            catch (Exception error)
            {
                if (!SaveStore.IsSaveError(error)) throw;
                Debug.WriteLine(error);
                stageWaveReadFailed = true;
            }
            ClearPan();
        }

        void CloseStageWavePicker()
        {
            stageWavePickerOpen = false;
            stageWaveReadFailed = false;
            stageWaveCampaigns.Clear();
            stageWaveCheckpoints.Clear();
            stageWaveRun = 0;
            stageWaveSelection = -1;
        }

        void SelectStageWaveRun(int run)
        {
            if (run < 0 || run >= stageWaveCampaigns.Count) return;
            stageWaveRun = run;
            stageWaveSelection = -1;
            stageWaveReadFailed = false;
            stageWaveCheckpoints.Clear();
            try
            {
                stageWaveCheckpoints.AddRange(saves.ListCheckpoints(stageWaveCampaigns[run], selectedStage));
                stageWaveSelection = stageWaveCheckpoints.Count - 1;
            }
            catch (Exception error)
            {
                if (!SaveStore.IsSaveError(error)) throw;
                Debug.WriteLine(error);
                stageWaveReadFailed = true;
            }
        }

        static RectangleF StageWaveCard(int index)
        {
            return new RectangleF(332 + index % StageWaveColumns * 264, 288 + index / StageWaveColumns * 88, 248, 73);
        }

        void DrawStageWavePicker(Graphics g)
        {
            Art.Rect(g, Art.A(207, Art.Ink), 0, 0, ViewWidth, ViewHeight);
            Art.Plaque(g, 304, 158, 832, 553, Art.Panel, Art.C(0x737e67));
            bool skirmish = Battlefield.IsSkirmishStage(selectedStage);
            Label(g, skirmish ? "从进攻节点继续" : "从指定波次继续", 332, 182, 29, Art.Paper, true, true);
            Label(g, (skirmish ? "攻防对抗" : "第 " + (selectedStage + 1) + " 关") + " · " + Battlefield.Stages[selectedStage].Name, 334, 235, 15, Art.Amber);

            if (stageWaveCampaigns.Count > 1)
            {
                Button(g, StageWaveNewer, "‹", false, stageWaveRun > 0);
                Button(g, StageWaveOlder, "›", false, stageWaveRun + 1 < stageWaveCampaigns.Count);
                CenterText(g, "战役记录 " + (stageWaveRun + 1) + " / " + stageWaveCampaigns.Count, 968, 236, 14, Art.Paper, true);
            }

            for (int i = 0; i < stageWaveCheckpoints.Count; i++)
            {
                SaveSlotInfo info = stageWaveCheckpoints[i].Info;
                RectangleF box = StageWaveCard(i);
                bool selected = i == stageWaveSelection;
                Color accent = selected ? Art.Amber : box.Contains(mouse) ? Art.Jade : Art.Edge;
                Art.Plaque(g, box.X, box.Y, box.Width, box.Height, selected ? Art.C(0x344137) : Art.C(0x1a2c27), accent);
                Label(g, CheckpointName(info), box.X + 13, box.Y + 10, 18, selected ? Art.Amber : Art.Paper, true);
                string timing = info.SavedUtc.ToLocalTime().ToString("MM-dd HH:mm") + (info.Backup ? " · 备份" : "");
                Label(g, Battle.EraName(info.Age) + "  /  " + timing, box.X + 14, box.Y + 45, 12, Art.Muted);
            }

            bool available = stageWaveSelection >= 0;
            bool victory = available && stageWaveCheckpoints[stageWaveSelection].Info.Phase == Phase.Won;
            if (available)
            {
                int wave = stageWaveCheckpoints[stageWaveSelection].Info.Wave;
                string hint = victory ? "该档位已通关，可查看结算。" : skirmish ? "从所选进攻节点恢复攻防对抗。" : "读取后进入第 " + (wave + 1) + " 波备战。";
                Label(g, hint, 333, 582, 14, Art.Muted);
            }
            else
            {
                Label(g, stageWaveReadFailed ? "无法读取这局的自动档。" : "这局暂无可读取的开局或结算自动档。",
                    333, 314, 15, stageWaveReadFailed ? Art.Red : Art.Muted);
            }
            Button(g, StageWaveBack, "返回关卡选择", false);
            Button(g, StageWaveContinue, victory ? "查看通关结算" : "继续所选进度", available, available);
        }

        void ResumeStageWave()
        {
            if (stageWaveSelection >= 0 && stageWaveSelection < stageWaveCheckpoints.Count)
                RestoreCheckpoint(stageWaveCheckpoints[stageWaveSelection]);
        }

        void ClickStageWavePicker(bool doubleClick)
        {
            if (StageWaveBack.Contains(mouse)) { CloseStageWavePicker(); return; }
            if (StageWaveContinue.Contains(mouse)) { ResumeStageWave(); return; }
            if (stageWaveCampaigns.Count > 1)
            {
                if (StageWaveNewer.Contains(mouse)) { SelectStageWaveRun(stageWaveRun - 1); return; }
                if (StageWaveOlder.Contains(mouse)) { SelectStageWaveRun(stageWaveRun + 1); return; }
            }
            for (int i = 0; i < stageWaveCheckpoints.Count; i++)
            {
                if (!StageWaveCard(i).Contains(mouse)) continue;
                stageWaveSelection = i;
                if (doubleClick) ResumeStageWave();
                return;
            }
        }

        void MoveStageWaveSelection(int offset)
        {
            if (stageWaveCheckpoints.Count > 0)
                stageWaveSelection = Math.Max(0, Math.Min(stageWaveCheckpoints.Count - 1, stageWaveSelection + offset));
        }

        void PressStageWavePickerKey(Keys key)
        {
            switch (key)
            {
                case Keys.Escape: CloseStageWavePicker(); break;
                case Keys.PageUp: SelectStageWaveRun(stageWaveRun - 1); break;
                case Keys.PageDown: SelectStageWaveRun(stageWaveRun + 1); break;
                case Keys.Left: MoveStageWaveSelection(-1); break;
                case Keys.Right: MoveStageWaveSelection(1); break;
                case Keys.Up: MoveStageWaveSelection(-StageWaveColumns); break;
                case Keys.Down: MoveStageWaveSelection(StageWaveColumns); break;
                case Keys.Enter:
                case Keys.Space: ResumeStageWave(); break;
            }
        }
    }
}
