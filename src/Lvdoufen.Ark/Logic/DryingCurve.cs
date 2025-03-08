using System;
using Lvdoufen.Ark.Contracts;
using Lvdoufen.Ark.Models;

namespace Lvdoufen.Ark.Logic
{
    // 薄层干燥按 Page 模型推，烘房与日晒共用一套参数，只改 k 的温度项
    public class DryingCurve
    {
        public const double EaJmol = 28400.0;   // 表观活化能，2024 年秋在烘房标过三档温度
        public const double GasR = 8.314;
        private const double ShapeN = 1.18;

        // 平衡含水率随环境湿度走，经验式，RH 取百分数
        public static double EquilibriumPct(double rhPct)
        {
            double aw = rhPct / 100.0;
            if (aw < 0.05) aw = 0.05;
            if (aw > 0.95) aw = 0.95;
            return Math.Round(8.2 * Math.Pow(aw, 1.35), 2);
        }
        public static double WetToDryBasis(double wbPct)
        {
            double w = wbPct / 100.0;
            return w >= 0.999 ? 0 : Math.Round(w / (1.0 - w), 4);
        }
        public static double DryToWetBasis(double dbRatio)
        {
            return Math.Round(dbRatio / (1.0 + dbRatio) * 100.0, 2);
        }

        // k 从标定温度外推到实测气温
        public static double RateAt(double kRef, double refC, double nowC)
        {
            double t1 = 273.15 + refC;
            double t2 = 273.15 + nowC;
            return kRef * Math.Exp(EaJmol / GasR * (1.0 / t1 - 1.0 / t2));
        }

        // 由一次烘干过程反推 k：n 固定，MR 实测后直接解
        public double FitK(double m0Pct, double mtPct, double mePct, double hours)
        {
            if (hours <= 0 || m0Pct <= mePct)
            {
                return 0;
            }
            double mr = (mtPct - mePct) / (m0Pct - mePct);
            if (mr <= 0.001)
            {
                mr = 0.001;
            }
            return Math.Round(-Math.Log(mr) / Math.Pow(hours, ShapeN), 5);
        }
        public double PredictHours(double k, double m0Pct, double mtPct, double mePct)
        {
            if (k <= 0 || m0Pct <= mePct)
            {
                return 0;
            }
            double mr = (mtPct - mePct) / (m0Pct - mePct);
            if (mr >= 1.0)
            {
                return 0;
            }
            return Math.Round(Math.Pow(-Math.Log(mr) / k, 1.0 / ShapeN), 2);
        }

        // 每脱 1 kg 水要多少电，烘房按风机加电热合计
        public static double KwhPerKgWater(double kwh, double wetKg, double dryKg)
        {
            double water = wetKg - dryKg;
            if (water <= 0)
            {
                return 0;
            }
            return Math.Round(kwh / water, 3);
        }
        public DryingResult Assess(DryTray tray, double targetMoisturePct, double measuredFinalPct)
        {
            if (tray == null || tray.WetKg <= 0)
            {
                return null;
            }
            double mePct = EquilibriumPct(tray.AirRhPct);
            // DryKg 按绝干计，WetKg 是入盘时的湿料重，终含水率只能用现场快检值
            double m0 = (tray.WetKg - tray.DryKg) / tray.WetKg * 100.0;
            double m1Wet = measuredFinalPct > 0 ? measuredFinalPct : targetMoisturePct;
            double mr = m1Wet <= mePct ? 0 : (m1Wet - mePct) / (m0 - mePct);
            double k = FitK(m0, m1Wet, mePct, tray.ElapsedHours);
            double need = PredictHours(k, m0, targetMoisturePct, mePct);

            var res = new DryingResult
            {
                InitialMoisturePct = Math.Round(m0, 2),
                FinalMoisturePct = Math.Round(m1Wet, 2),
                MoistureRatio = Math.Round(mr, 3),
                PageK = k,
                PageN = ShapeN,
                PredictedHours = need,
                KwhPerKg = KwhPerKgWater(tray.KilnKwh, tray.WetKg, tray.DryKg)
            };
            res.Blocks.Add(new CalcBlock
            {
                Label = "初始含水率（湿基）", Value = res.InitialMoisturePct, UnitText = "%",
                Formula = "w₀ = (m_湿 − m_干)/m_湿"
            });
            res.Blocks.Add(new CalcBlock
            {
                Label = "平衡含水率", Value = mePct, UnitText = "%",
                Formula = "w_e = 8.2·a_w^1.35", Caveat = "a_w 取烘房相对湿度的百分数折算"
            });
            res.Blocks.Add(new CalcBlock
            {
                Label = "水分比", Value = res.MoistureRatio, UnitText = "—",
                Formula = "MR = (M − M_e)/(M₀ − M_e)"
            });
            res.Blocks.Add(new CalcBlock
            {
                Label = "Page 速率常数", Value = k, UnitText = "1/h^n",
                Formula = "MR = exp(−k·t^n)，n=1.18"
            });
            res.Blocks.Add(new CalcBlock
            {
                Label = "续烘至 " + targetMoisturePct.ToString("0") + "% 所需", Value = need, UnitText = "h",
                Formula = "t = (−ln MR_k / k)^(1/n)"
            });
            if (tray.UsedKiln && tray.KilnKwh > 0)
            {
                res.Blocks.Add(new CalcBlock
                {
                    Label = "单位脱水耗电", Value = res.KwhPerKg, UnitText = "kWh/kg",
                    Formula = "e = E / (m_湿 − m_干)"
                });
            }
            return res;
        }
    }
}
