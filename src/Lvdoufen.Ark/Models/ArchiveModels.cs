using System;
using System.Collections.Generic;

namespace Lvdoufen.Ark.Models
{
    // 古法九道，序号即工艺先后，改顺序会连带影响台账外键
    public enum CraftStage
    {
        Soak = 1,
        Grind = 2,
        Sieve = 3,
        Settle = 4,
        Ferment = 5,
        Sheet = 6,
        Steam = 7,
        Cut = 8,
        SunDry = 9
    }

    public enum DossierState
    {
        Draft = 0,
        Reviewed = 1,
        Released = 2,
        Superseded = 3
    }

    public class InheritorProfile
    {
        public long Id { get; set; }
        public string Code { get; set; }          // 形如 LC-2019-014
        public string FullName { get; set; }
        public string LevelName { get; set; }      // 县级 / 市级 / 省级
        public int BirthYear { get; set; }
        public int StartYear { get; set; }
        public string WorkshopLabel { get; set; }
        public string Lineage { get; set; }        // 师承脉络，自由文本
        public string[] StrongStages { get; set; }
        public DateTime FiledOn { get; set; }
        public bool Active { get; set; }
        public int PracticedYears(int asOfYear)
        {
            int span = asOfYear - StartYear;
            return span < 0 ? 0 : span;
        }
    }

    public class OralNote
    {
        public long Id { get; set; }
        public long OwnerId { get; set; }
        public DateTime RecordedAt { get; set; }
        public int DurationSec { get; set; }
        public string Topic { get; set; }
        public string Summary { get; set; }
        public string TranscriptPath { get; set; }
        public bool Verified { get; set; }
    }

    public class MediaRef
    {
        public long Id { get; set; }
        public long OwnerId { get; set; }
        public CraftStage Stage { get; set; }
        public string Kind { get; set; }           // video / photo / scan
        public string RelativePath { get; set; }
        public double LengthSec { get; set; }
        public string Checksum { get; set; }
    }

    public class CraftDossier
    {
        public long Id { get; set; }
        public string DossierNo { get; set; }
        public string RecipeName { get; set; }
        public int Revision { get; set; }
        public DossierState State { get; set; }
        public long AuthorId { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? ReleasedAt { get; set; }
        public string Remark { get; set; }

        public bool CanEdit()
        {
            return State == DossierState.Draft || State == DossierState.Reviewed;
        }
    }

    // 一条工序参数，归属某个档案版本；上限下限来自老匠人口述与实测统计
    public class StageParamEntry
    {
        public long Id { get; set; }
        public long DossierId { get; set; }
        public CraftStage Stage { get; set; }
        public string ParamKey { get; set; }
        public double NominalValue { get; set; }
        public double LowerBound { get; set; }
        public double UpperBound { get; set; }
        public string UnitText { get; set; }
        public bool Critical { get; set; }

        public double Span()
        {
            return UpperBound - LowerBound;
        }

        public double Midpoint()
        {
            return (UpperBound + LowerBound) / 2.0;
        }
    }
}
