using System;
using System.Collections.Generic;

namespace Lvdoufen.Ark.Contracts
{
    public class Envelope<T>
    {
        public int Code { get; set; }
        public string Message { get; set; }
        public T Payload { get; set; }
        public long ElapsedMs { get; set; }

        public static Envelope<T> Ok(T data, string msg = "完成")
        {
            return new Envelope<T> { Code = 0, Message = msg, Payload = data };
        }

        public static Envelope<T> Fail(int code, string msg)
        {
            return new Envelope<T> { Code = code, Message = msg, Payload = default(T) };
        }

        public bool Good
        {
            get { return Code == 0; }
        }
    }
    public class FieldIssue
    {
        public string Field { get; set; }
        public string Level { get; set; }     // block / warn / note
        public string Hint { get; set; }
        public double Measured { get; set; }
        public double Bound { get; set; }
    }

    // 计算面板一行：界面上左列是项目名，右列是数值，鼠标悬停看公式
    public class CalcBlock
    {
        public string Label { get; set; }
        public double Value { get; set; }
        public string UnitText { get; set; }
        public string Formula { get; set; }
        public string Caveat { get; set; }
    }
    public class SlurryResult
    {
        public double SpecificGravity { get; set; }
        public double DrySolidPct { get; set; }
        public double SlurryMassKg { get; set; }
        public double StarchInSlurryKg { get; set; }
        public double WaterToAddKg { get; set; }
        public List<CalcBlock> Blocks { get; set; }

        public SlurryResult()
        {
            Blocks = new List<CalcBlock>();
        }
    }

    public class ExtractionResult
    {
        public double TrueStarchKg { get; set; }
        public double RecoveryPct { get; set; }
        public double NetYieldPct { get; set; }
        public double StandardizedYieldPct { get; set; }
        public double WaterUptakePct { get; set; }
        public double EffectiveSoakIndex { get; set; }
        public List<CalcBlock> Blocks { get; set; }

        public ExtractionResult()
        {
            Blocks = new List<CalcBlock>();
        }
    }

    public class FermentResult
    {
        public double EquivalentHours { get; set; }
        public double TargetHours { get; set; }
        public double ProgressPct { get; set; }
        public double AcidDropPh { get; set; }
        public double PredictedFinishHour { get; set; }
        public string Advice { get; set; }
        public List<CalcBlock> Blocks { get; set; }

        public FermentResult()
        {
            Blocks = new List<CalcBlock>();
        }
    }

    public class DryingResult
    {
        public double InitialMoisturePct { get; set; }
        public double FinalMoisturePct { get; set; }
        public double MoistureRatio { get; set; }
        public double PageK { get; set; }
        public double PageN { get; set; }
        public double PredictedHours { get; set; }
        public double KwhPerKg { get; set; }
        public List<CalcBlock> Blocks { get; set; }

        public DryingResult()
        {
            Blocks = new List<CalcBlock>();
        }
    }

    public class ScoreItem
    {
        public string Name { get; set; }
        public double Raw { get; set; }
        public double Score { get; set; }
        public double Weight { get; set; }
        public string Verdict { get; set; }
    }
    public class BatchJudgement
    {
        public long BatchId { get; set; }
        public string BatchNo { get; set; }
        public double TotalScore { get; set; }
        public string Grade { get; set; }       // 优 / 良 / 合格 / 待返工
        public string Verdict { get; set; }
        public List<ScoreItem> Items { get; set; }
        public List<FieldIssue> Issues { get; set; }

        public BatchJudgement()
        {
            Items = new List<ScoreItem>();
            Issues = new List<FieldIssue>();
        }
    }

    public class TimelineNode
    {
        public string StageName { get; set; }
        public DateTime At { get; set; }
        public string Mark { get; set; }        // done / active / idle
        public string Note { get; set; }
    }

    public class KpiCard
    {
        public string Title { get; set; }
        public string ValueText { get; set; }
        public string DeltaText { get; set; }
        public bool DeltaUp { get; set; }
        public string SubText { get; set; }
    }
    public class PageSlice<T>
    {
        public List<T> Rows { get; set; }
        public int Total { get; set; }
        public int PageIndex { get; set; }
        public int PageSize { get; set; }

        public PageSlice()
        {
            Rows = new List<T>();
        }

        public int PageCount
        {
            get { return PageSize <= 0 ? 0 : (Total + PageSize - 1) / PageSize; }
        }
    }

    public class ReportArtifact
    {
        public string FilePath { get; set; }
        public int RowCount { get; set; }
        public DateTime GeneratedAt { get; set; }
        public string Digest { get; set; }
    }
}
