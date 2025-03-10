using System;
using System.Collections.Generic;
using Lvdoufen.Ark.Contracts;
using Lvdoufen.Ark.Models;

namespace Lvdoufen.Ark.Logic
{
    // 出厂前的五项判定。权重按老师傅的经验排：含水率最要紧，色泽最软
    public class BatchScreening
    {
        public const double TargetMoisture = 12.0;
        private static readonly double[] WeightBag = { 0.26, 0.24, 0.20, 0.16, 0.14 };

        // 抽样十条测条宽，样本标准差用 n−1
        public double WidthCvPct(IList<double> widths)
        {
            if (widths == null || widths.Count < 2)
            {
                return 0;
            }
            double sum = 0;
            foreach (double w in widths)
            {
                sum += w;
            }
            double avg = sum / widths.Count;
            if (avg <= 0)
            {
                return 0;
            }
            double sq = 0;
            for (int i = 0; i < widths.Count; i++)
            {
                double d = widths[i] - avg;
                sq += d * d;
            }
            double sd = Math.Sqrt(sq / (widths.Count - 1));
            return Math.Round(sd / avg * 100.0, 2);
        }
        // 分段线性打分：good 以上满分，excellent 之外掉到 0
        private static double PiecewiseScore(double value, double best, double pass,
            double fail, bool lowerBetter)
        {
            if (lowerBetter)
            {
                if (value <= best) return 100;
                if (value >= fail) return 0;
                if (value <= pass)
                {
                    return 100 - (value - best) / (pass - best) * 20.0;
                }
                return 80 - (value - pass) / (fail - pass) * 80.0;
            }
            if (value >= best) return 100;
            if (value <= fail) return 0;
            if (value >= pass)
            {
                return 100 - (best - value) / (best - pass) * 20.0;
            }
            return 80 - (pass - value) / (pass - fail) * 80.0;
        }
        public BatchJudgement Judge(long batchId, string batchNo, InspectionSheet sheet, CutRun cut)
        {
            var jd = new BatchJudgement { BatchId = batchId, BatchNo = batchNo };
            if (sheet == null)
            {
                jd.Grade = "缺检";
                jd.Verdict = "未录质检单，不能出厂";
                jd.Issues.Add(new FieldIssue { Field = "质检测量", Level = "block", Hint = "缺质检单" });
                return jd;
            }

            double cvFromCut = cut == null ? sheet.WidthCvPct : WidthCvPct(cut.SampleWidthsMm);
            double cv = cvFromCut > 0 ? cvFromCut : sheet.WidthCvPct;

            double s1 = PiecewiseScore(sheet.MoisturePct, TargetMoisture, 13.5, 15.5, true);
            double s2 = PiecewiseScore(sheet.StarchPurityPct, 86.0, 80.0, 72.0, false);
            double s3 = PiecewiseScore(sheet.BrokenPct, 2.0, 5.0, 9.0, true);
            double s4 = PiecewiseScore(cv, 3.0, 6.0, 10.0, true);
            double s5 = PiecewiseScore(sheet.ColorScore, 8, 6, 3, false);

            string[] slotName = { "含水率", "淀粉纯度", "断条率", "条宽变异", "色泽" };
            double[] rawVal = { sheet.MoisturePct, sheet.StarchPurityPct, sheet.BrokenPct, cv, sheet.ColorScore };
            double[] subScore = { s1, s2, s3, s4, s5 };
            for (int slot = 0; slot < slotName.Length; slot++)
            {
                jd.Items.Add(new ScoreItem
                {
                    Name = slotName[slot], Raw = rawVal[slot],
                    Score = Math.Round(subScore[slot], 1), Weight = WeightBag[slot]
                });
            }

            double total = s1 * WeightBag[0] + s2 * WeightBag[1] + s3 * WeightBag[2]
                + s4 * WeightBag[3] + s5 * WeightBag[4];
            jd.TotalScore = Math.Round(total, 1);

            if (sheet.MoisturePct > 15.5 || s2 <= 0)
            {
                jd.Grade = "待返工";
            }
            else if (total >= 90)
            {
                jd.Grade = "优";
            }
            else if (total >= 80)
            {
                jd.Grade = "良";
            }
            else if (total >= 70)
            {
                jd.Grade = "合格";
            }
            else
            {
                jd.Grade = "待返工";
            }

            if (sheet.MoisturePct > 13.5)
            {
                jd.Issues.Add(new FieldIssue
                {
                    Field = "含水率", Level = "warn", Hint = "超过 13.5%，需回烘",
                    Measured = sheet.MoisturePct, Bound = 13.5
                });
            }
            if (cv > 6.0)
            {
                jd.Issues.Add(new FieldIssue
                {
                    Field = "条宽变异", Level = "warn", Hint = "刀距需复核",
                    Measured = cv, Bound = 6.0
                });
            }
            if (sheet.BrokenPct > 5.0)
            {
                jd.Issues.Add(new FieldIssue
                {
                    Field = "断条率", Level = "warn", Hint = "偏脆，查干燥速率",
                    Measured = sheet.BrokenPct, Bound = 5.0
                });
            }

            jd.Verdict = jd.Grade == "待返工"
                ? "暂缓入库，按提示复检"
                : "结论：" + jd.Grade + "，可入库并归档";
            return jd;
        }
    }
}
