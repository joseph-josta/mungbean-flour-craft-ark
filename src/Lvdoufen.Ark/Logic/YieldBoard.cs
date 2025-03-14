using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Lvdoufen.Ark.Contracts;
using Lvdoufen.Ark.Data;

namespace Lvdoufen.Ark.Logic
{
    // 工作台与月报：指标一律按批次口径聚合，不做跨月平滑
    public class ReportService : IReportWorkspace
    {
        private readonly CraftStore _db;
        private readonly CalcDesk _calc;

        public ReportService(CraftStore db, CalcDesk calc)
        {
            _db = db;
            _calc = calc;
        }

        public Envelope<List<KpiCard>> Dashboard()
        {
            DateTime first = new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1);
            string monthStart = first.ToString("yyyy-MM-dd");
            int batchCnt = (int)_db.ScalarDouble("SELECT COUNT(*) FROM raw_batch WHERE received_on >= $d",
                CraftStore.P("$d", monthStart));
            double passRate = _db.ScalarDouble(
                @"SELECT CASE WHEN COUNT(*)=0 THEN 0
                          ELSE SUM(CASE WHEN verdict IN ('优','良','合格') THEN 1 ELSE 0 END)*100.0/COUNT(*)
                     END FROM inspection_sheet WHERE sampled_at >= $d",
                CraftStore.P("$d", monthStart));
            double avgYield = _db.ScalarDouble(
                @"SELECT COALESCE(AVG(yield_pct),0) FROM v_batch_yield WHERE batch_id IN
                    (SELECT id FROM raw_batch WHERE received_on >= $d)",
                CraftStore.P("$d", monthStart));

            var probe = _db.Query("SELECT id FROM raw_batch ORDER BY received_on DESC LIMIT 1",
                r => r.GetInt64(0));
            double avgRecovery = 0;
            double delta = 0;
            if (probe.Count > 0)
            {
                var res = _calc.Extraction(probe[0]);
                if (res.Good && res.Payload != null)
                {
                    avgRecovery = res.Payload.RecoveryPct;
                    delta = avgRecovery - 61.0;    // 上季留档基线 61.0%
                }
            }

            var cards = new List<KpiCard>
            {
                new KpiCard
                {
                    Title = "本月入库批次", ValueText = batchCnt.ToString() + " 批",
                    SubText = "含待检 " + CountPending() + " 批", DeltaText = "较上月",
                    DeltaUp = batchCnt > 0
                },
                new KpiCard
                {
                    Title = "最近批次提取率", ValueText = avgRecovery.ToString("0.0") + "%",
                    DeltaText = (delta >= 0 ? "+" : "") + delta.ToString("0.0") + " pt",
                    DeltaUp = delta >= 0, SubText = "对照上季基线 61.0%"
                },
                new KpiCard
                {
                    Title = "质检合格率", ValueText = passRate.ToString("0.0") + "%",
                    DeltaText = passRate >= 90 ? "达标" : "偏低", DeltaUp = passRate >= 90,
                    SubText = "优、良、合格合并口径"
                },
                new KpiCard
                {
                    Title = "平均出品率", ValueText = avgYield.ToString("0.0") + "%",
                    DeltaText = "干基", DeltaUp = avgYield >= 45, SubText = "取 v_batch_yield 视图"
                }
            };
            return Envelope<List<KpiCard>>.Ok(cards);
        }
        private int CountPending()
        {
            return (int)_db.ScalarDouble(@"SELECT COUNT(*) FROM raw_batch b WHERE NOT EXISTS
                (SELECT 1 FROM inspection_sheet s WHERE s.batch_id=b.id)");
        }

        public Envelope<List<double>> YieldTrend(int lastNBatches)
        {
            var rows = _db.Query(@"SELECT yield_pct FROM v_batch_yield
                                    ORDER BY batch_id DESC LIMIT $n", r => Math.Round(r.GetDouble(0), 2),
                CraftStore.P("$n", lastNBatches));
            rows.Reverse();
            return Envelope<List<double>>.Ok(rows);
        }

        // 导出 CSV，Excel 双击可开；末位附 MD5 前 12 位，方便和纸质台账对账
        public Envelope<ReportArtifact> ExportMonthly(ReportScope scope, string folder)
        {
            if (scope.To < scope.From)
            {
                return Envelope<ReportArtifact>.Fail(4101, "结束日期早于开始日期");
            }
            Directory.CreateDirectory(folder);
            var sb = new StringBuilder();
            sb.AppendLine("批次号,品种,入库日期,原料净重kg,成品干重kg,出品率%,含水率%,结论");
            var rows = _db.Query(@"SELECT b.batch_no, COALESCE(b.variety,''), b.received_on, b.net_kg,
                        COALESCE((SELECT SUM(d.dry_kg) FROM dry_tray d WHERE d.batch_id=b.id),0),
                        COALESCE((SELECT s.moisture FROM inspection_sheet s WHERE s.batch_id=b.id
                                  ORDER BY s.sampled_at DESC LIMIT 1),0),
                        COALESCE((SELECT s.verdict FROM inspection_sheet s WHERE s.batch_id=b.id
                                  ORDER BY s.sampled_at DESC LIMIT 1),'未检')
                     FROM raw_batch b WHERE b.received_on BETWEEN $f AND $t
                     ORDER BY b.received_on",
                r => new
                {
                    No = r.GetString(0),
                    Variety = r.GetString(1),
                    Day = r.GetString(2),
                    Net = r.GetDouble(3),
                    Dry = r.GetDouble(4),
                    Moisture = r.GetDouble(5),
                    Verdict = r.GetString(6)
                },
                CraftStore.P("$f", scope.From.ToString("yyyy-MM-dd")),
                CraftStore.P("$t", scope.To.ToString("yyyy-MM-dd")));

            foreach (var row in rows)
            {
                double yieldPct = row.Net <= 0 ? 0 : row.Dry / row.Net * 100.0;
                var cells = new string[8];
                cells[0] = row.No;
                cells[1] = row.Variety;
                cells[2] = row.Day;
                cells[3] = row.Net.ToString("0.##", CultureInfo.InvariantCulture);
                cells[4] = row.Dry.ToString("0.##", CultureInfo.InvariantCulture);
                cells[5] = yieldPct.ToString("0.00", CultureInfo.InvariantCulture);
                cells[6] = row.Moisture.ToString("0.00", CultureInfo.InvariantCulture);
                cells[7] = row.Verdict;
                sb.AppendLine(string.Join(",", cells));
            }

            string file = Path.Combine(folder, "绿豆粉工艺月报_" + scope.From.ToString("yyyyMM")
                + "-" + scope.To.ToString("yyyyMM") + ".csv");
            File.WriteAllText(file, sb.ToString(), new UTF8Encoding(true));
            string digest;
            using (var md5 = MD5.Create())
            {
                byte[] h = md5.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()));
                digest = BitConverter.ToString(h).Replace("-", "").Substring(0, 12);
            }
            var art = new ReportArtifact
            {
                FilePath = file,
                RowCount = rows.Count,
                GeneratedAt = DateTime.Now,
                Digest = digest
            };
            _db.AppendAudit("report", "导出月报", Path.GetFileName(file), rows.Count + " 行");
            return Envelope<ReportArtifact>.Ok(art, "已导出 " + rows.Count + " 行");
        }
    }
}
