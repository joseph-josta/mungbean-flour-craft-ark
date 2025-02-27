using System;
using System.Collections.Generic;
using Lvdoufen.Ark.Models;

namespace Lvdoufen.Ark.Contracts
{
    // 界面提交到业务层的入参，一律走这里，页面不直接拼 SQL
    public class BatchRegisterRequest
    {
        public string BatchNo { get; set; }
        public string VarietyName { get; set; }
        public string OriginArea { get; set; }
        public int HarvestYear { get; set; }
        public double ThousandGrainGram { get; set; }
        public double MoisturePct { get; set; }
        public double StarchOnDryBasis { get; set; }
        public double ImpurityPct { get; set; }
        public double NetWeightKg { get; set; }
        public DateTime ReceivedOn { get; set; }
        public string StorageBin { get; set; }
        public string Actor { get; set; }
    }

    public class SoakEntryRequest
    {
        public long BatchId { get; set; }
        public DateTime StartAt { get; set; }
        public DateTime EndAt { get; set; }
        public double BeanKg { get; set; }
        public double WaterKg { get; set; }
        public double DrainedKg { get; set; }
        public double RoomTempC { get; set; }
        public List<SoakReading> Readings { get; set; }
        public string Actor { get; set; }

        public SoakEntryRequest()
        {
            Readings = new List<SoakReading>();
        }
    }

    public class SlurryEntryRequest
    {
        public long BatchId { get; set; }
        public double DiscGapMm { get; set; }
        public int RotorRpm { get; set; }
        public double FeedKgPerHour { get; set; }
        public double SlurryKg { get; set; }
        public double Baume { get; set; }
        public double TempC { get; set; }
        public int PassCount { get; set; }
        public string MillCode { get; set; }
        public int MeshMicron { get; set; }
        public double PassedKg { get; set; }
        public double RetainedKg { get; set; }
        public double RestHours { get; set; }
        public double CakeKg { get; set; }
        public double TurbidityNtu { get; set; }
        public string Actor { get; set; }
    }

    public class FermentEntryRequest
    {
        public long BatchId { get; set; }
        public string VatCode { get; set; }
        public double TargetHours { get; set; }
        public double StartPh { get; set; }
        public double EndPh { get; set; }
        public double AcidityGpl { get; set; }
        public double InsulationGrade { get; set; }
        public List<FermentReading> Readings { get; set; }
        public string Actor { get; set; }

        public FermentEntryRequest()
        {
            Readings = new List<FermentReading>();
        }

        public double MaxTemp()
        {
            double top = double.MinValue;
            foreach (var rd in Readings)
            {
                if (rd.VatTempC > top) top = rd.VatTempC;
            }
            return Readings.Count == 0 ? 0 : top;
        }
    }

    public class DryingEntryRequest
    {
        public long BatchId { get; set; }
        public string TrayNo { get; set; }
        public double LoadKgPerM2 { get; set; }
        public double AirTempC { get; set; }
        public double AirRhPct { get; set; }
        public double SunHours { get; set; }
        public DateTime EnterAt { get; set; }
        public DateTime LeaveAt { get; set; }
        public double WetKg { get; set; }
        public double DryKg { get; set; }
        public bool UsedKiln { get; set; }
        public double KilnKwh { get; set; }
        public string Actor { get; set; }
    }

    public class InspectEntryRequest
    {
        public long BatchId { get; set; }
        public double MoisturePct { get; set; }
        public double AshPct { get; set; }
        public double StarchPurityPct { get; set; }
        public double BrokenPct { get; set; }
        public double WidthCvPct { get; set; }
        public int ColorScore { get; set; }
        public string Notes { get; set; }
        public string Actor { get; set; }
    }

    public class DossierPublishRequest
    {
        public long DossierId { get; set; }
        public int Revision { get; set; }
        public string Approver { get; set; }
        public DateTime? EffectiveFrom { get; set; }
    }

    public class ReportScope
    {
        public DateTime From { get; set; }
        public DateTime To { get; set; }
        public string VarietyFilter { get; set; }
        public bool IncludeRejected { get; set; }
    }
}
