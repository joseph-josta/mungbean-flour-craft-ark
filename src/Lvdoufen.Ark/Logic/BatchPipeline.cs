using System;
using System.Collections.Generic;
using Lvdoufen.Ark.Contracts;
using Lvdoufen.Ark.Data;
using Lvdoufen.Ark.Models;

namespace Lvdoufen.Ark.Logic
{
    // 工序台账的写入通道。每道工序都按「先校验、再落库、后记审计」的次序走
    public class BatchService : IBatchWorkspace
    {
        private readonly CraftStore _db;
        private readonly CraftRuleGuard _guard;
        private readonly BatchScreening _screen = new BatchScreening();

        public BatchService(CraftStore db, CraftRuleGuard guard)
        {
            _db = db;
            _guard = guard;
        }

        public Envelope<RawBeanBatch> RegisterBatch(BatchRegisterRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.BatchNo))
            {
                DateTime stamp = req.ReceivedOn == default(DateTime) ? DateTime.Now : req.ReceivedOn;
                req.BatchNo = _db.NextBatchNo(stamp);
            }
            if (req.MoisturePct < 6.0 || req.MoisturePct > 20.0)
            {
                return Envelope<RawBeanBatch>.Fail(1201, "原粮含水率应在 6%~20% 之间");
            }
            if (req.StarchOnDryBasis < 35.0 || req.StarchOnDryBasis > 78.0)
            {
                return Envelope<RawBeanBatch>.Fail(1202, "干基淀粉含量超出常规区间");
            }
            if (req.NetWeightKg <= 0)
            {
                return Envelope<RawBeanBatch>.Fail(1203, "入库净重必须大于零");
            }

            _guard.NoteDuplicate(req.BatchNo);
            long id = _db.ExecReturningId(@"INSERT INTO raw_batch(batch_no, variety, origin_area, harvest_year,
                    tgw_g, moisture_pct, starch_dry, impurity_pct, net_kg, received_on, storage_bin)
                VALUES($no, $v, $o, $hy, $tgw, $m, $s, $imp, $kg, $d, $bin)",
                CraftStore.P("$no", req.BatchNo), CraftStore.P("$v", req.VarietyName),
                CraftStore.P("$o", req.OriginArea), CraftStore.P("$hy", req.HarvestYear),
                CraftStore.P("$tgw", req.ThousandGrainGram), CraftStore.P("$m", req.MoisturePct),
                CraftStore.P("$s", req.StarchOnDryBasis), CraftStore.P("$imp", req.ImpurityPct),
                CraftStore.P("$kg", req.NetWeightKg),
                CraftStore.P("$d", req.ReceivedOn.ToString("yyyy-MM-dd")),
                CraftStore.P("$bin", req.StorageBin));

            var bean = new RawBeanBatch
            {
                Id = id,
                BatchNo = req.BatchNo,
                VarietyName = req.VarietyName,
                OriginArea = req.OriginArea,
                HarvestYear = req.HarvestYear,
                ThousandGrainGram = req.ThousandGrainGram,
                MoisturePct = req.MoisturePct,
                StarchOnDryBasis = req.StarchOnDryBasis,
                ImpurityPct = req.ImpurityPct,
                NetWeightKg = req.NetWeightKg,
                ReceivedOn = req.ReceivedOn,
                StorageBin = req.StorageBin
            };
            _db.AppendAudit(req.Actor, "登记原料批次", req.BatchNo,
                "净重 " + req.NetWeightKg.ToString("0.##") + " kg");
            return Envelope<RawBeanBatch>.Ok(bean, "批次 " + req.BatchNo + " 已建立");
        }

        public Envelope<long> SaveSoak(SoakEntryRequest req)
        {
            if (req.EndAt <= req.StartAt)
            {
                return Envelope<long>.Fail(1301, "出缸时间应晚于入缸时间");
            }
            double hours = (req.EndAt - req.StartAt).TotalHours;
            if (hours < 2.0 || hours > 36.0)
            {
                return Envelope<long>.Fail(1302, "浸泡时长 " + hours.ToString("0.#") + " 小时不合常规（2~36 h）");
            }
            if (req.WaterKg < req.BeanKg)
            {
                return Envelope<long>.Fail(1303, "加水应不少于豆重的 1 倍");
            }
            _guard.CheckStamp(req.BatchId, req.StartAt, "入缸");

            long sid = _db.ExecReturningId(@"INSERT INTO soak_session(batch_id, start_at, end_at,
                    bean_kg, water_kg, drained_kg, room_temp_c)
                VALUES($b, $s, $e, $bk, $wk, $dk, $rc)",
                CraftStore.P("$b", req.BatchId),
                CraftStore.P("$s", req.StartAt.ToString("yyyy-MM-dd HH:mm")),
                CraftStore.P("$e", req.EndAt.ToString("yyyy-MM-dd HH:mm")),
                CraftStore.P("$bk", req.BeanKg), CraftStore.P("$wk", req.WaterKg),
                CraftStore.P("$dk", req.DrainedKg), CraftStore.P("$rc", req.RoomTempC));

            foreach (var rd in req.Readings)
            {
                _db.Exec("INSERT INTO soak_reading(session_id, at_time, temp_c) VALUES($s, $t, $c)",
                    CraftStore.P("$s", sid),
                    CraftStore.P("$t", rd.At.ToString("yyyy-MM-dd HH:mm")),
                    CraftStore.P("$c", rd.WaterTempC));
            }
            _db.AppendAudit(req.Actor, "浸泡记录", "soak#" + sid, hours.ToString("0.0") + " 小时");
            return Envelope<long>.Ok(sid, "浸泡记录已保存");
        }

        public Envelope<long> SaveSlurry(SlurryEntryRequest req)
        {
            _guard.RequirePreviousStage(req.BatchId, CraftStage.Grind);
            double corrected = SlurryMath.BaumeCorrected(req.Baume, req.TempC);
            var measured = new Dictionary<string, double>
            {
                { "浆液波美度", corrected },
                { "磨浆温度", req.TempC }
            };
            var issues = _guard.CheckAgainstBaseline(CraftStage.Grind, measured);
            CraftRuleGuard.ThrowIfBlocked(issues);

            long gid = _db.ExecReturningId(@"INSERT INTO grind_run(batch_id, disc_gap, rotor_rpm, feed_kgh,
                    slurry_kg, baume, slurry_tc, pass_count, mill_code)
                VALUES($b, $g, $r, $f, $m, $c, $t, $p, $mc)",
                CraftStore.P("$b", req.BatchId), CraftStore.P("$g", req.DiscGapMm),
                CraftStore.P("$r", req.RotorRpm), CraftStore.P("$f", req.FeedKgPerHour),
                CraftStore.P("$m", req.SlurryKg), CraftStore.P("$c", corrected),
                CraftStore.P("$t", req.TempC), CraftStore.P("$p", req.PassCount),
                CraftStore.P("$mc", req.MillCode));

            if (req.MeshMicron > 0 && req.PassedKg > 0)
            {
                _db.Exec(@"INSERT INTO sieve_pass(batch_id, mesh_micron, passed_kg, retained_kg, screen_changed)
                           VALUES($b, $mesh, $pk, $rk, 0)",
                    CraftStore.P("$b", req.BatchId), CraftStore.P("$mesh", req.MeshMicron),
                    CraftStore.P("$pk", req.PassedKg), CraftStore.P("$rk", req.RetainedKg));
            }

            if (req.RestHours > 0 && req.CakeKg > 0)
            {
                CraftRuleGuard.CrossCheckBaume(corrected, req.Baume);
                _db.Exec(@"INSERT INTO settling_tank(batch_id, tank_code, fill_cm, baume, rest_hours,
                               ambient_c, cake_kg, turbidity, skimmed)
                           VALUES($b, 'T-1', 0, $bm, $rh, 0, $ck, $tb, 0)",
                    CraftStore.P("$b", req.BatchId), CraftStore.P("$bm", corrected),
                    CraftStore.P("$rh", req.RestHours), CraftStore.P("$ck", req.CakeKg),
                    CraftStore.P("$tb", req.TurbidityNtu));
            }

            _db.AppendAudit(req.Actor, "磨浆筛分", "batch#" + req.BatchId,
                "校正后 " + corrected.ToString("0.00") + "°Bé");
            return Envelope<long>.Ok(gid, "磨浆记录已保存");
        }

        public Envelope<long> SaveFerment(FermentEntryRequest req)
        {
            _guard.RequirePreviousStage(req.BatchId, CraftStage.Ferment);
            if (req.MaxTemp() > 42.0)
            {
                return Envelope<long>.Fail(1401, "缸温超过 42 ℃，乳酸菌会失活，请先降温");
            }
            var measured = new Dictionary<string, double> { { "发酵温度", req.MaxTemp() } };
            var issues = _guard.CheckAgainstBaseline(CraftStage.Ferment, measured);

            long vid = _db.ExecReturningId(@"INSERT INTO ferment_vat(batch_id, vat_code, target_h,
                    start_ph, end_ph, acidity_gpl, insulation)
                VALUES($b, $vc, $th, $p0, $p1, $ac, $ins)",
                CraftStore.P("$b", req.BatchId), CraftStore.P("$vc", req.VatCode),
                CraftStore.P("$th", req.TargetHours), CraftStore.P("$p0", req.StartPh),
                CraftStore.P("$p1", req.EndPh), CraftStore.P("$ac", req.AcidityGpl),
                CraftStore.P("$ins", req.InsulationGrade));

            foreach (var rd in req.Readings)
            {
                _db.Exec("INSERT INTO ferment_reading(vat_id, at_time, temp_c, ph_val) VALUES($v, $t, $c, $p)",
                    CraftStore.P("$v", vid),
                    CraftStore.P("$t", rd.At.ToString("yyyy-MM-dd HH:mm")),
                    CraftStore.P("$c", rd.VatTempC), CraftStore.P("$p", rd.PhValue));
            }
            _db.AppendAudit(req.Actor, "发酵记录", "vat#" + vid,
                "目标 " + req.TargetHours.ToString("0.#") + " h");
            if (issues.Count > 0)
            {
                return Envelope<long>.Ok(vid, "已保存，但有 " + issues.Count + " 项参数偏离基线");
            }
            return Envelope<long>.Ok(vid, "发酵记录已保存");
        }

        public Envelope<long> SaveDrying(DryingEntryRequest req)
        {
            if (req.DryKg <= 0 || req.WetKg <= req.DryKg)
            {
                return Envelope<long>.Fail(1501, "干重应小于湿重且大于零");
            }
            long did = _db.ExecReturningId(@"INSERT INTO dry_tray(batch_id, tray_no, load_kgm2, air_tc,
                    air_rh, sun_h, enter_at, leave_at, wet_kg, dry_kg, used_kiln, kiln_kwh)
                VALUES($b, $t, $l, $at, $rh, $sun, $en, $lv, $wk, $dk, $uk, $kw)",
                CraftStore.P("$b", req.BatchId), CraftStore.P("$t", req.TrayNo),
                CraftStore.P("$l", req.LoadKgPerM2), CraftStore.P("$at", req.AirTempC),
                CraftStore.P("$rh", req.AirRhPct), CraftStore.P("$sun", req.SunHours),
                CraftStore.P("$en", req.EnterAt.ToString("yyyy-MM-dd HH:mm")),
                CraftStore.P("$lv", req.LeaveAt.ToString("yyyy-MM-dd HH:mm")),
                CraftStore.P("$wk", req.WetKg), CraftStore.P("$dk", req.DryKg),
                CraftStore.P("$uk", req.UsedKiln ? 1 : 0), CraftStore.P("$kw", req.KilnKwh));
            _db.AppendAudit(req.Actor, "晾晒记录", "tray#" + did,
                "脱水 " + (req.WetKg - req.DryKg).ToString("0.##") + " kg");
            return Envelope<long>.Ok(did, "晾晒记录已保存");
        }

        public Envelope<InspectionSheet> SaveInspection(InspectEntryRequest req)
        {
            if (req.MoisturePct <= 0 || req.MoisturePct > 30)
            {
                return Envelope<InspectionSheet>.Fail(1601, "含水率读数不合常理，请复称");
            }
            if (req.ColorScore < 1 || req.ColorScore > 9)
            {
                return Envelope<InspectionSheet>.Fail(1602, "色泽按 1~9 级比色卡打分");
            }
            var noRows = _db.Query("SELECT batch_no FROM raw_batch WHERE id=$b", r => r.GetString(0),
                CraftStore.P("$b", req.BatchId));
            string batchNo = noRows.Count == 0 ? "?" : noRows[0];

            var cut = LoadCut(req.BatchId);
            double cv = cut == null ? req.WidthCvPct : _screen.WidthCvPct(cut.SampleWidthsMm);
            var sheet = new InspectionSheet
            {
                BatchId = req.BatchId,
                SampledAt = DateTime.Now,
                MoisturePct = req.MoisturePct,
                AshPct = req.AshPct,
                StarchPurityPct = req.StarchPurityPct,
                BrokenPct = req.BrokenPct,
                WidthCvPct = cv > 0 ? cv : req.WidthCvPct,
                ColorScore = req.ColorScore,
                Notes = req.Notes,
                InspectorCode = req.Actor
            };
            var jd = _screen.Judge(req.BatchId, batchNo, sheet, cut);
            sheet.Verdict = jd.Grade;

            long iid = _db.ExecReturningId(@"INSERT INTO inspection_sheet(batch_id, sampled_at, moisture,
                    ash, purity, broken, width_cv, color, verdict, notes, inspector)
                VALUES($b, $t, $m, $a, $p, $br, $cv, $c, $v, $n, $ins)",
                CraftStore.P("$b", req.BatchId),
                CraftStore.P("$t", sheet.SampledAt.ToString("yyyy-MM-dd HH:mm")),
                CraftStore.P("$m", sheet.MoisturePct), CraftStore.P("$a", sheet.AshPct),
                CraftStore.P("$p", sheet.StarchPurityPct), CraftStore.P("$br", sheet.BrokenPct),
                CraftStore.P("$cv", sheet.WidthCvPct), CraftStore.P("$c", sheet.ColorScore),
                CraftStore.P("$v", sheet.Verdict), CraftStore.P("$n", req.Notes),
                CraftStore.P("$ins", req.Actor));
            sheet.Id = iid;
            _db.AppendAudit(req.Actor, "质检判定", batchNo, "得分 " + jd.TotalScore.ToString("0.0"));
            return Envelope<InspectionSheet>.Ok(sheet, "判定：" + jd.Grade);
        }
        private CutRun LoadCut(long batchId)
        {
            var rows = _db.Query(@"SELECT blade_mm, speed_mms, strip_len, broken_cnt, total_cnt, widths_csv
                                   FROM cut_run WHERE batch_id=$b ORDER BY id DESC LIMIT 1",
                r => new CutRun
                {
                    BladeMm = r.GetDouble(0),
                    SpeedMmPerSec = r.IsDBNull(1) ? 0 : r.GetDouble(1),
                    StripLengthMm = r.IsDBNull(2) ? 0 : r.GetDouble(2),
                    BrokenPieces = r.IsDBNull(3) ? 0 : r.GetInt32(3),
                    TotalPieces = r.IsDBNull(4) ? 0 : r.GetInt32(4),
                    SampleWidthsMm = ParseCsv(r.IsDBNull(5) ? "" : r.GetString(5))
                }, CraftStore.P("$b", batchId));
            return rows.Count == 0 ? null : rows[0];
        }

        // 宽度序列存成逗号串，抽样条数不多，够用又省一张子表
        internal static List<double> ParseCsv(string text)
        {
            var bag = new List<double>();
            if (string.IsNullOrWhiteSpace(text))
            {
                return bag;
            }
            foreach (string piece in text.Split(','))
            {
                double v;
                if (double.TryParse(piece.Trim(), out v))
                {
                    bag.Add(v);
                }
            }
            return bag;
        }

        public Envelope<List<TimelineNode>> TimelineOf(long batchId)
        {
            DateTime soakIn = StampOf("soak_session", "start_at", batchId);
            DateTime soakOut = StampOf("soak_session", "end_at", batchId);
            DateTime dryOut = StampOf("dry_tray", "leave_at", batchId);
            DateTime sampled = StampOf("inspection_sheet", "sampled_at", batchId);
            double vatTarget = _db.ScalarDouble(
                "SELECT COALESCE(MAX(target_h),0) FROM ferment_vat WHERE batch_id=$b",
                CraftStore.P("$b", batchId));

            var nodes = new List<TimelineNode>();
            nodes.Add(Node("入缸浸泡", soakIn, "加水没过豆面"));
            nodes.Add(Node("磨浆筛分", soakOut, "浆液过 100 目"));
            nodes.Add(Node("沉淀发酵", soakOut.AddHours(vatTarget),
                vatTarget > 0 ? "目标 " + vatTarget.ToString("0.#") + " h" : "待登记"));
            nodes.Add(Node("旋皮蒸制切条",
                dryOut == DateTime.MinValue ? DateTime.MinValue : dryOut.AddHours(-8), "铜旋子摊皮"));
            nodes.Add(Node("晾晒入库", dryOut, "含水率待判"));
            nodes.Add(Node("抽样质检", sampled, "五项判定"));
            return Envelope<List<TimelineNode>>.Ok(nodes);
        }
        private DateTime StampOf(string table, string column, long batchId)
        {
            string sql = "SELECT " + column + " FROM " + table
                + " WHERE batch_id=$b ORDER BY id DESC LIMIT 1";
            var rows = _db.Query(sql,
                r => DateTime.Parse(r.GetString(0)), CraftStore.P("$b", batchId));
            return rows.Count == 0 ? DateTime.MinValue : rows[0];
        }

        private static TimelineNode Node(string stage, DateTime at, string note)
        {
            return new TimelineNode
            {
                StageName = stage,
                At = at,
                Mark = at == DateTime.MinValue ? "idle" : "done",
                Note = at == DateTime.MinValue ? "未登记" : note
            };
        }

        public Envelope<PageSlice<RawBeanBatch>> RecentBatches(int pageIndex, int pageSize)
        {
            int total = (int)_db.ScalarDouble("SELECT COUNT(*) FROM raw_batch");
            var slice = new PageSlice<RawBeanBatch>
            {
                Total = total,
                PageIndex = pageIndex,
                PageSize = pageSize
            };
            slice.Rows = _db.Query(@"SELECT id, batch_no, variety, moisture_pct, starch_dry, net_kg, received_on
                                     FROM raw_batch ORDER BY received_on DESC, id DESC
                                     LIMIT $take OFFSET $skip",
                r => new RawBeanBatch
                {
                    Id = r.GetInt64(0),
                    BatchNo = r.GetString(1),
                    VarietyName = r.IsDBNull(2) ? "" : r.GetString(2),
                    MoisturePct = r.GetDouble(3),
                    StarchOnDryBasis = r.GetDouble(4),
                    NetWeightKg = r.GetDouble(5),
                    ReceivedOn = DateTime.Parse(r.GetString(6))
                },
                CraftStore.P("$take", pageSize), CraftStore.P("$skip", pageIndex * pageSize));
            return Envelope<PageSlice<RawBeanBatch>>.Ok(slice);
        }
    }
}
