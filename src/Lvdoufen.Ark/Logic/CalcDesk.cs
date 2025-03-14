using System;
using System.Collections.Generic;
using Lvdoufen.Ark.Contracts;
using Lvdoufen.Ark.Data;
using Lvdoufen.Ark.Models;

namespace Lvdoufen.Ark.Logic
{
    // 计算台是界面右侧那块公式面板的数据源，只管算与不落库
    public class CalcDesk : ICalcWorkspace
    {
        private readonly CraftStore _db;
        private readonly CraftRuleGuard _guard;
        private readonly ExtractionLedger _ledger;
        private readonly FermentClock _clock = new FermentClock();
        private readonly DryingCurve _dryer = new DryingCurve();
        private readonly BatchScreening _screen = new BatchScreening();

        public CalcDesk(CraftStore db, CraftRuleGuard guard)
        {
            _db = db;
            _guard = guard;
            _ledger = new ExtractionLedger(db);
        }

        public Envelope<SlurryResult> Slurry(SlurryEntryRequest req)
        {
            if (req.SlurryKg <= 0)
            {
                return Envelope<SlurryResult>.Fail(2101, "浆液重量为空");
            }
            if (req.Baume <= 0 || req.Baume > 30)
            {
                return Envelope<SlurryResult>.Fail(2102, "波美度读数越界，比重计可能未校准");
            }
            double corr = SlurryMath.BaumeCorrected(req.Baume, req.TempC);
            double dryPct = SlurryMath.DrySolidPct(corr);
            // 浆里干物不全是淀粉，掺入麸皮细渣后按 0.86 折
            double starchKg = req.SlurryKg * dryPct / 100.0 * 0.86;
            var settleRule = _guard.BaselineOf(CraftStage.Settle);
            double target = 12.0;
            StageParamEntry rule;
            if (settleRule.TryGetValue("静置浆浓度", out rule))
            {
                target = rule.NominalValue;
            }
            var sheet = SlurryMath.ComposeSheet(req.SlurryKg, req.Baume, req.TempC, starchKg, target);
            if (target > 0 && target < corr)
            {
                double hours = SlurryMath.RestHoursFor(46.0, SlurryMath.SettlingVelocity(28.0, 1.48, 1.02, 1.6));
                sheet.Blocks.Add(new CalcBlock
                {
                    Label = "按 28 μm 粒径静置下限", Value = hours, UnitText = "h",
                    Formula = "t ≥ H / (d²Δρg/18μ) × 1.1", Caveat = "浆温低时黏度上升，实际需加时"
                });
            }
            return Envelope<SlurryResult>.Ok(sheet);
        }

        public Envelope<ExtractionResult> Extraction(long batchId)
        {
            var res = _ledger.Build(batchId);
            if (res == null)
            {
                return Envelope<ExtractionResult>.Fail(2103, "批次不存在或已删除");
            }
            return Envelope<ExtractionResult>.Ok(res);
        }

        public Envelope<FermentResult> Fermentation(FermentEntryRequest req)
        {
            if (req.Readings.Count < 2)
            {
                return Envelope<FermentResult>.Fail(2104, "至少两次缸温打点才能折算等效时长");
            }
            var vat = new FermentVat
            {
                BatchId = req.BatchId,
                VatCode = req.VatCode,
                TargetHours = req.TargetHours,
                StartPh = req.StartPh,
                EndPh = req.EndPh,
                AcidityGpl = req.AcidityGpl,
                InsulationGrade = req.InsulationGrade,
                Readings = req.Readings
            };
            var res = _clock.Assess(vat);
            if (req.AcidityGpl > 0)
            {
                res.Blocks.Add(new CalcBlock
                {
                    Label = "滴定酸度（乳酸计）", Value = req.AcidityGpl, UnitText = "g/L",
                    Formula = "TA = V_NaOH·c·90.08 / V_样"
                });
            }
            return Envelope<FermentResult>.Ok(res);
        }

        public Envelope<DryingResult> Drying(DryingEntryRequest req)
        {
            var tray = new DryTray
            {
                BatchId = req.BatchId,
                TrayNo = req.TrayNo,
                LoadKgPerM2 = req.LoadKgPerM2,
                AirTempC = req.AirTempC,
                AirRhPct = req.AirRhPct,
                SunHours = req.SunHours,
                EnterAt = req.EnterAt,
                LeaveAt = req.LeaveAt,
                WetKg = req.WetKg,
                DryKg = req.DryKg,
                UsedKiln = req.UsedKiln,
                KilnKwh = req.KilnKwh
            };
            var res = _dryer.Assess(tray, BatchScreening.TargetMoisture, LastMoisture(req.BatchId));
            if (res == null)
            {
                return Envelope<DryingResult>.Fail(2105, "湿重为空，无法计算水分比");
            }
            return Envelope<DryingResult>.Ok(res);
        }

        // 现场快检的含水率优先；没有质检单时按 13.2% 估，至少让曲线能算下去
        private double LastMoisture(long batchId)
        {
            double m = _db.ScalarDouble(
                @"SELECT COALESCE(moisture,0) FROM inspection_sheet WHERE batch_id=$b
                  ORDER BY sampled_at DESC LIMIT 1", CraftStore.P("$b", batchId));
            return m > 0 ? m : 13.2;
        }

        public Envelope<BatchJudgement> Judge(long batchId)
        {
            var rows = _db.Query(@"SELECT batch_no FROM raw_batch WHERE id=$b", r => r.GetString(0),
                CraftStore.P("$b", batchId));
            if (rows.Count == 0)
            {
                return Envelope<BatchJudgement>.Fail(2106, "批次不存在");
            }
            var sheets = _db.Query(@"SELECT moisture, ash, purity, broken, width_cv, color, notes
                                     FROM inspection_sheet WHERE batch_id=$b
                                     ORDER BY sampled_at DESC LIMIT 1",
                r => new InspectionSheet
                {
                    BatchId = batchId,
                    MoisturePct = r.GetDouble(0),
                    AshPct = r.GetDouble(1),
                    StarchPurityPct = r.GetDouble(2),
                    BrokenPct = r.GetDouble(3),
                    WidthCvPct = r.GetDouble(4),
                    ColorScore = r.GetInt32(5),
                    Notes = r.IsDBNull(6) ? "" : r.GetString(6)
                }, CraftStore.P("$b", batchId));
            var judgement = _screen.Judge(batchId, rows[0], sheets.Count == 0 ? null : sheets[0], null);
            return Envelope<BatchJudgement>.Ok(judgement);
        }
    }
}
