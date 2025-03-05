using System;
using System.Collections.Generic;
using Lvdoufen.Ark.Contracts;
using Lvdoufen.Ark.Data;
using Lvdoufen.Ark.Models;

namespace Lvdoufen.Ark.Logic
{
    // 提取率与出品率的口径都在这里，报表和质检都调它，免得两处算得不一样
    public class ExtractionLedger
    {
        private readonly CraftStore _db;
        private const double StdMoisture = 12.0;   // 折算干粉的口径含水率
        private const double SoakQ10 = 2.1;
        public ExtractionLedger(CraftStore db)
        {
            _db = db;
        }
        public RawBeanBatch LoadBatch(long id)
        {
            var got = _db.Query("SELECT batch_no, variety, origin_area, harvest_year, tgw_g," +
                " moisture_pct, starch_dry, impurity_pct, net_kg, received_on, storage_bin" +
                " FROM raw_batch WHERE id=$i",
                r => new RawBeanBatch
                {
                    Id = id,
                    BatchNo = r.GetString(0),
                    VarietyName = r.IsDBNull(1) ? "" : r.GetString(1),
                    OriginArea = r.IsDBNull(2) ? "" : r.GetString(2),
                    HarvestYear = r.IsDBNull(3) ? 0 : r.GetInt32(3),
                    ThousandGrainGram = r.IsDBNull(4) ? 0 : r.GetDouble(4),
                    MoisturePct = r.GetDouble(5),
                    StarchOnDryBasis = r.GetDouble(6),
                    ImpurityPct = r.IsDBNull(7) ? 0 : r.GetDouble(7),
                    NetWeightKg = r.GetDouble(8),
                    ReceivedOn = DateTime.Parse(r.GetString(9)),
                    StorageBin = r.IsDBNull(10) ? "" : r.GetString(10)
                }, CraftStore.P("$i", id));
            return got.Count == 0 ? null : got[0];
        }
        public SoakSession LoadSoak(long batchId)
        {
            var rows = _db.Query(@"SELECT id, start_at, end_at, bean_kg, water_kg, drained_kg, room_temp_c
                                   FROM soak_session WHERE batch_id=$b
                                   ORDER BY start_at DESC LIMIT 1",
                r => new SoakSession
                {
                    Id = r.GetInt64(0),
                    BatchId = batchId,
                    StartAt = DateTime.Parse(r.GetString(1)),
                    EndAt = DateTime.Parse(r.GetString(2)),
                    BeanMassKg = r.GetDouble(3),
                    WaterMassKg = r.GetDouble(4),
                    DrainedMassKg = r.IsDBNull(5) ? 0 : r.GetDouble(5),
                    RoomTempC = r.IsDBNull(6) ? 0 : r.GetDouble(6)
                }, CraftStore.P("$b", batchId));

            if (rows.Count == 0)
            {
                return null;
            }
            var soak = rows[0];
            soak.Readings = _db.Query(
                "SELECT at_time, temp_c FROM soak_reading WHERE session_id=$s ORDER BY at_time",
                r => new SoakReading { At = DateTime.Parse(r.GetString(0)), WaterTempC = r.GetDouble(1) },
                CraftStore.P("$s", soak.Id));
            return soak;
        }

        // 吸水率：泡透的豆子增重六成往上，低于五成基本算没泡透

        public double WaterUptakePct(SoakSession soak)
        {
            if (soak == null || soak.BeanMassKg <= 0 || soak.DrainedMassKg <= 0)
            {
                return 0;
            }
            return Math.Round((soak.DrainedMassKg - soak.BeanMassKg) / soak.BeanMassKg * 100.0, 2);
        }

        // 等效浸泡指数：以 25 ℃ 为基准，水温每高 10 ℃ 速率翻 2.1 倍，读数之间梯形积分
        public double EffectiveSoakIndex(SoakSession soak)
        {
            if (soak == null || soak.Readings == null || soak.Readings.Count < 2)
            {
                return 0;
            }
            double acc = 0;
            var pts = soak.Readings;
            for (int i = 1; i < pts.Count; i++)
            {
                double dt = (pts[i].At - pts[i - 1].At).TotalHours;
                if (dt <= 0)
                {
                    continue;
                }
                double tAvg = (pts[i].WaterTempC + pts[i - 1].WaterTempC) / 2.0;
                acc += dt * Math.Pow(SoakQ10, (tAvg - 25.0) / 10.0);
            }
            return Math.Round(acc, 2);
        }
        public double SieveRetentionPct(long batchId)
        {
            var passes = _db.Query("SELECT mesh_micron, passed_kg, retained_kg FROM sieve_pass WHERE batch_id=$b",
                r => new SievePass
                {
                    MeshMicron = r.GetInt32(0),
                    PassedKg = r.GetDouble(1),
                    RetainedKg = r.GetDouble(2)
                }, CraftStore.P("$b", batchId));
            if (passes.Count == 0)
            {
                return 0;
            }
            double fine = 0;
            double coarse = 0;
            foreach (var p in passes)
            {
                fine += p.PassedKg;
                coarse += p.RetainedKg;
            }
            return fine + coarse <= 0 ? 0 : Math.Round(coarse / (fine + coarse) * 100.0, 2);
        }
        public ExtractionResult Build(long batchId)
        {
            var bean = LoadBatch(batchId);
            if (bean == null)
            {
                return null;
            }
            var soak = LoadSoak(batchId);
            double dryOut = _db.ScalarDouble(
                "SELECT COALESCE(SUM(dry_kg),0) FROM dry_tray WHERE batch_id=$b", CraftStore.P("$b", batchId));
            double moisture = _db.ScalarDouble(
                @"SELECT COALESCE(moisture,12) FROM inspection_sheet WHERE batch_id=$b
                  ORDER BY sampled_at DESC LIMIT 1", CraftStore.P("$b", batchId));
            double purity = _db.ScalarDouble(
                @"SELECT COALESCE(purity,80) FROM inspection_sheet WHERE batch_id=$b
                  ORDER BY sampled_at DESC LIMIT 1", CraftStore.P("$b", batchId));
            double turbid = _db.ScalarDouble(
                @"SELECT COALESCE(turbidity,60) FROM settling_tank WHERE batch_id=$b
                  ORDER BY id DESC LIMIT 1", CraftStore.P("$b", batchId));

            double theoStarch = bean.TheoreticalStarchKg;
            double starchOut = dryOut * purity / 100.0;
            double recovery = theoStarch <= 0 ? 0 : starchOut / theoStarch * 100.0;
            double netYield = bean.NetWeightKg <= 0 ? 0 : dryOut / bean.NetWeightKg * 100.0;
            double stdDry = dryOut * (100.0 - moisture) / (100.0 - StdMoisture);
            double stdYield = bean.NetWeightKg <= 0 ? 0 : stdDry / bean.NetWeightKg * 100.0;
            double carryLoss = turbid * 0.06;
            if (carryLoss > 3.5)
            {
                carryLoss = 3.5;
            }

            var res = new ExtractionResult
            {
                TrueStarchKg = Math.Round(starchOut, 3),
                RecoveryPct = Math.Round(recovery, 2),
                NetYieldPct = Math.Round(netYield, 2),
                StandardizedYieldPct = Math.Round(stdYield, 2),
                WaterUptakePct = WaterUptakePct(soak),
                EffectiveSoakIndex = EffectiveSoakIndex(soak)
            };
            res.Blocks.Add(new CalcBlock
            {
                Label = "干物质量", Value = Math.Round(bean.DryMassKg, 2), UnitText = "kg",
                Formula = "m_dm = m·(1 − w_原)"
            });
            res.Blocks.Add(new CalcBlock
            {
                Label = "理论淀粉量", Value = Math.Round(theoStarch, 2), UnitText = "kg",
                Formula = "m_st,0 = m_dm · s_干基"
            });
            res.Blocks.Add(new CalcBlock
            {
                Label = "提取率", Value = Math.Round(recovery, 2), UnitText = "%",
                Formula = "η = m_成·k_纯 / m_st,0 × 100%", Caveat = "纯度取最近一次质检"
            });
            res.Blocks.Add(new CalcBlock
            {
                Label = "折 12% 含水出品率", Value = Math.Round(stdYield, 2), UnitText = "%",
                Formula = "Y₁₂ = m_成(100−w)/(100−12)/m_原"
            });
            res.Blocks.Add(new CalcBlock
            {
                Label = "上清液夹带损失（估）", Value = Math.Round(carryLoss, 2), UnitText = "%",
                Formula = "λ ≈ 0.06·T_浊", Caveat = "浊度按 NTU 计，封顶 3.5%"
            });
            return res;
        }
    }
}
