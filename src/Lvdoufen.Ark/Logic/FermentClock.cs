using System;
using System.Collections.Generic;
using Lvdoufen.Ark.Contracts;
using Lvdoufen.Ark.Models;

namespace Lvdoufen.Ark.Logic
{
    // 老缸发酵靠天吃饭，二十四小时里温度能差七八度，按墙钟时长记会误导
    public class FermentClock
    {
        private const double Q10 = 2.6;
        private const double TrefC = 28.0;
        private static double InsulationFactor(double grade)
        {
            if (grade >= 2)
            {
                return 1.07;
            }
            if (grade >= 1)
            {
                return 1.04;
            }
            return 1.0;
        }

        // 分段梯形积分，每两点之间用平均温度折算成 28 ℃ 下的等效小时
        public double EquivalentHours(FermentVat vat)
        {
            if (vat == null || vat.Readings == null || vat.Readings.Count < 2)
            {
                return 0;
            }
            double k = InsulationFactor(vat.InsulationGrade);
            double acc = 0;
            var pts = vat.Readings;
            for (int i = 1; i < pts.Count; i++)
            {
                double dh = (pts[i].At - pts[i - 1].At).TotalHours;
                if (dh <= 0)
                {
                    continue;
                }
                double tMid = (pts[i].VatTempC + pts[i - 1].VatTempC) * 0.5;
                acc += dh * Math.Pow(Q10, (tMid - TrefC) / 10.0) * k;
            }
            return Math.Round(acc, 2);
        }
        // 当前缸温下的剩余墙钟时间，供班组长判断是否加班
        public double RemainingWallHours(FermentVat vat, double eqDone)
        {
            double remainEq = vat.TargetHours - eqDone;
            if (remainEq <= 0)
            {
                return 0;
            }
            double lastT = vat.Readings != null && vat.Readings.Count > 0
                ? vat.Readings[vat.Readings.Count - 1].VatTempC
                : TrefC;
            double rate = Math.Pow(Q10, (lastT - TrefC) / 10.0) * InsulationFactor(vat.InsulationGrade);
            if (rate <= 0.05)
            {
                return 48.0;
            }
            return Math.Round(remainEq / rate, 2);
        }

        // 滴定酸度，以乳酸计（g/L）：耗碱体积 mL、浓度 mol/L、取样 mL
        public double LacticAcidGpl(double naohMl, double molarity, double sampleMl)
        {
            if (sampleMl <= 0)
            {
                return 0;
            }
            return Math.Round(naohMl * molarity * 90.08 / sampleMl, 3);
        }
        public FermentResult Assess(FermentVat vat)
        {
            if (vat == null)
            {
                return null;
            }
            double eq = EquivalentHours(vat);
            double progress = vat.TargetHours <= 0 ? 0 : eq / vat.TargetHours * 100.0;
            double drop = vat.StartPh - vat.EndPh;
            double remainWall = RemainingWallHours(vat, eq);

            var res = new FermentResult
            {
                EquivalentHours = eq,
                TargetHours = vat.TargetHours,
                ProgressPct = Math.Round(progress, 1),
                AcidDropPh = Math.Round(drop, 2),
                PredictedFinishHour = remainWall
            };

            if (progress >= 100 && drop >= 0.35)
            {
                res.Advice = "可以起缸，转下道旋皮";
            }
            else if (progress >= 100 && drop < 0.35)
            {
                res.Advice = "时长够了但酸度没起来，查一下缸口是否漏风、" + "浆温是否低于 "
                    + TrefC.ToString("0") + " ℃";
            }
            else if (progress >= 80)
            {
                res.Advice = "再过约 " + remainWall.ToString("0.#") + " 小时取样复测";
            }
            else
            {
                res.Advice = "继续保温，按现缸温约需 " + remainWall.ToString("0.#") + " 小时";
            }

            res.Blocks.Add(new CalcBlock
            {
                Label = "等效发酵时长", Value = eq, UnitText = "h",
                Formula = "TTE = Σ Δt·2.6^((T−28)/10)·k_保温", Caveat = "基准 28 ℃，敞口 k=1.00"
            });
            res.Blocks.Add(new CalcBlock
            {
                Label = "目标完成度", Value = res.ProgressPct, UnitText = "%",
                Formula = "φ = TTE / T_目标 × 100%"
            });
            res.Blocks.Add(new CalcBlock
            {
                Label = "pH 降幅", Value = res.AcidDropPh, UnitText = "—",
                Formula = "ΔpH = pH₀ − pH₁", Caveat = "低于 0.35 视为未起酸"
            });
            return res;
        }
    }
}
