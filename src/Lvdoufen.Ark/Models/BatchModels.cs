using System;
using System.Collections.Generic;

namespace Lvdoufen.Ark.Models
{
    // 原料批次：含水量与干基淀粉含量是后续提取率折算的两把尺子
    public class RawBeanBatch
    {
        public long Id { get; set; }
        public string BatchNo { get; set; }        // MB-20250312-07
        public string VarietyName { get; set; }
        public string OriginArea { get; set; }
        public int HarvestYear { get; set; }
        public double ThousandGrainGram { get; set; }
        public double MoisturePct { get; set; }
        public double StarchOnDryBasis { get; set; }   // 干基淀粉含量，百分数
        public double ImpurityPct { get; set; }
        public double NetWeightKg { get; set; }
        public DateTime ReceivedOn { get; set; }
        public string StorageBin { get; set; }

        public double DryMassKg
        {
            get { return NetWeightKg * (1.0 - MoisturePct / 100.0); }
        }

        public double TheoreticalStarchKg
        {
            get { return DryMassKg * StarchOnDryBasis / 100.0; }
        }
    }

    public class SoakReading
    {
        public DateTime At { get; set; }
        public double WaterTempC { get; set; }
    }

    // 浸泡：水温波动大，一次记录不够，按小时打点
    public class SoakSession
    {
        public long Id { get; set; }
        public long BatchId { get; set; }
        public DateTime StartAt { get; set; }
        public DateTime EndAt { get; set; }
        public double BeanMassKg { get; set; }
        public double WaterMassKg { get; set; }
        public double DrainedMassKg { get; set; }
        public double RoomTempC { get; set; }
        public List<SoakReading> Readings { get; set; }

        public SoakSession()
        {
            Readings = new List<SoakReading>();
        }

        public double Hours
        {
            get { return Math.Round((EndAt - StartAt).TotalHours, 2); }
        }

        public double WaterRatio()
        {
            return BeanMassKg <= 0 ? 0 : WaterMassKg / BeanMassKg;
        }
    }

    public class GrindRun
    {
        public long Id { get; set; }
        public long BatchId { get; set; }
        public double DiscGapMm { get; set; }
        public int RotorRpm { get; set; }
        public double FeedKgPerHour { get; set; }
        public double SlurryMassKg { get; set; }
        public double SlurryBaume { get; set; }
        public double SlurryTempC { get; set; }
        public int PassCount { get; set; }
        public string MillCode { get; set; }
    }

    public class SievePass
    {
        public long Id { get; set; }
        public long BatchId { get; set; }
        public int MeshMicron { get; set; }
        public double PassedKg { get; set; }
        public double RetainedKg { get; set; }
        public bool ScreenReplaced { get; set; }

        public double RetentionPct()
        {
            double total = PassedKg + RetainedKg;
            return total <= 0 ? 0 : RetainedKg / total * 100.0;
        }
    }

    // 沉淀池：老法子靠静置，浊度是判断上层清液是否可排的硬指标
    public class SettlingTank
    {
        public long Id { get; set; }
        public long BatchId { get; set; }
        public string TankCode { get; set; }
        public double FillHeightCm { get; set; }
        public double SlurryBaume { get; set; }
        public double RestHours { get; set; }
        public double AmbientC { get; set; }
        public double StarchCakeKg { get; set; }
        public double SupernatantTurbidityNtu { get; set; }
        public bool Skimmed { get; set; }
    }

    public class FermentReading
    {
        public DateTime At { get; set; }
        public double VatTempC { get; set; }
        public double? PhValue { get; set; }
    }

    // 发酵缸：自然发酵靠室温，夏季三五小时起酸，冬季要压缸保温，等效时长在别处折算
    public class FermentVat
    {
        public long Id { get; set; }
        public long BatchId { get; set; }
        public string VatCode { get; set; }
        public double TargetHours { get; set; }
        public double StartPh { get; set; }
        public double EndPh { get; set; }
        public double AcidityGpl { get; set; }
        public double InsulationGrade { get; set; }   // 0 敞口 / 1 棉被 / 2 保温套
        public List<FermentReading> Readings { get; set; }

        public FermentVat()
        {
            Readings = new List<FermentReading>();
        }

        public double WallHours
        {
            get
            {
                if (Readings == null || Readings.Count < 2)
                {
                    return 0;
                }
                return (Readings[Readings.Count - 1].At - Readings[0].At).TotalHours;
            }
        }
    }

    // 旋皮：铜旋子直径与舀浆量决定单张厚薄，厚薄再影响蒸制时间
    public class SheetRun
    {
        public long Id { get; set; }
        public long BatchId { get; set; }
        public double PanDiameterCm { get; set; }
        public double LadleGram { get; set; }
        public double PanTempC { get; set; }
        public double ThicknessMm { get; set; }
        public int SheetCount { get; set; }
        public string OperatorCode { get; set; }

        public double PanAreaDm2
        {
            get
            {
                double r = PanDiameterCm / 20.0;
                return Math.PI * r * r;
            }
        }

        public double LoadGramPerDm2
        {
            get
            {
                double area = PanAreaDm2;
                return area <= 0 ? 0 : LadleGram / area;
            }
        }
    }

    public class SteamRun
    {
        public long Id { get; set; }
        public long BatchId { get; set; }
        public double SteamTempC { get; set; }
        public double Minutes { get; set; }
        public int LayerCount { get; set; }
        public double ChamberRhPct { get; set; }
        public double BatchMassKg { get; set; }
        public double SteamKg { get; set; }

        public double SteamPerKg()
        {
            return BatchMassKg <= 0 ? 0 : SteamKg / BatchMassKg;
        }
    }

    // 切条：宽度由刀距定，抽检十条算变异系数，超过阈值判切口不匀
    public class CutRun
    {
        public long Id { get; set; }
        public long BatchId { get; set; }
        public double BladeMm { get; set; }
        public double SpeedMmPerSec { get; set; }
        public double StripLengthMm { get; set; }
        public int BrokenPieces { get; set; }
        public int TotalPieces { get; set; }
        public List<double> SampleWidthsMm { get; set; }

        public CutRun()
        {
            SampleWidthsMm = new List<double>();
        }

        public double BrokenRatePct
        {
            get
            {
                return TotalPieces <= 0 ? 0 : BrokenPieces * 100.0 / TotalPieces;
            }
        }
    }

    // 晾晒盘：晴天靠日晒，阴天转烘房，两条路径都记温湿度
    public class DryTray
    {
        public long Id { get; set; }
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

        public double ElapsedHours
        {
            get { return Math.Max(0.0, (LeaveAt - EnterAt).TotalHours); }
        }
    }

    // 质检单：含水率、淀粉纯度、断条率、宽度变异、色泽五项，加权后给结论
    public class InspectionSheet
    {
        public long Id { get; set; }
        public long BatchId { get; set; }
        public DateTime SampledAt { get; set; }
        public double MoisturePct { get; set; }
        public double AshPct { get; set; }
        public double StarchPurityPct { get; set; }
        public double BrokenPct { get; set; }
        public double WidthCvPct { get; set; }
        public int ColorScore { get; set; }          // 1~9，老匠人比色卡打分
        public string Verdict { get; set; }
        public string Notes { get; set; }
        public string InspectorCode { get; set; }
    }
}
