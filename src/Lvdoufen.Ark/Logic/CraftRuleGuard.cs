using System;
using System.Collections.Generic;
using Lvdoufen.Ark.Contracts;
using Lvdoufen.Ark.Data;
using Lvdoufen.Ark.Models;

namespace Lvdoufen.Ark.Logic
{
    public class RuleBrokenException : Exception
    {
        public RuleBrokenException(string msg) : base(msg) { }
    }

    // 业务规则约束 + 运行时逻辑检验：谁能录、录进来合不合理，都在这一层卡
    public class CraftRuleGuard
    {
        private readonly CraftStore _db;
        public CraftRuleGuard(CraftStore db)
        {
            _db = db;
        }
        public Dictionary<string, StageParamEntry> BaselineOf(CraftStage stage)
        {
            var bag = new Dictionary<string, StageParamEntry>(StringComparer.OrdinalIgnoreCase);
            var rows = _db.Query(@"SELECT p.param_key, p.nominal, p.lower_bnd, p.upper_bnd,
                                          p.unit_text, p.critical
                                   FROM stage_param p
                                   JOIN craft_dossier d ON d.id = p.dossier_id
                                  WHERE p.stage = $s AND d.state = 2
                                  ORDER BY d.revision DESC",
                r => new StageParamEntry
                {
                    Stage = stage,
                    ParamKey = r.GetString(0),
                    NominalValue = r.GetDouble(1),
                    LowerBound = r.GetDouble(2),
                    UpperBound = r.GetDouble(3),
                    UnitText = r.IsDBNull(4) ? "" : r.GetString(4),
                    Critical = !r.IsDBNull(5) && r.GetInt32(5) == 1
                }, CraftStore.P("$s", (int)stage));
            foreach (var row in rows)
            {
                if (!bag.ContainsKey(row.ParamKey))
                {
                    bag.Add(row.ParamKey, row);
                }
            }
            return bag;
        }

        // 偏差率以区间半宽为分母，区间越窄越敏感
        public static double DeviationRatio(StageParamEntry rule, double measured)
        {
            double half = rule.Span() / 2.0;
            if (half <= 0)
            {
                return measured == rule.NominalValue ? 0 : 9.99;
            }
            return Math.Round(Math.Abs(measured - rule.NominalValue) / half, 3);
        }
        public List<FieldIssue> CheckAgainstBaseline(CraftStage stage, IDictionary<string, double> measured)
        {
            var issues = new List<FieldIssue>();
            var rules = BaselineOf(stage);
            foreach (var kv in measured)
            {
                StageParamEntry rule;
                if (!rules.TryGetValue(kv.Key, out rule))
                {
                    continue;
                }
                double v = kv.Value;
                if (v < rule.LowerBound || v > rule.UpperBound)
                {
                    bool hard = rule.Critical || DeviationRatio(rule, v) > 1.6;
                    issues.Add(new FieldIssue
                    {
                        Field = rule.ParamKey,
                        Level = hard ? "block" : "warn",
                        Hint = rule.ParamKey + " 落在 " + rule.LowerBound.ToString("0.##") + "~"
                            + rule.UpperBound.ToString("0.##") + rule.UnitText + " 之外",
                        Measured = v,
                        Bound = v < rule.LowerBound ? rule.LowerBound : rule.UpperBound
                    });
                }
            }
            return issues;
        }
        public static void ThrowIfBlocked(IEnumerable<FieldIssue> issues)
        {
            var hard = new List<string>();
            foreach (var it in issues)
            {
                if (it.Level == "block")
                {
                    hard.Add(it.Hint);
                }
            }
            if (hard.Count > 0)
            {
                throw new RuleBrokenException(string.Join("；", hard));
            }
        }
        private double CountOf(string table, long batchId)
        {
            return _db.ScalarDouble("SELECT COUNT(*) FROM " + table + " WHERE batch_id=$b",
                CraftStore.P("$b", batchId));
        }

        // 工序先后不能倒挂：上道没记，下道不许提交
        public void RequirePreviousStage(long batchId, CraftStage stage)
        {
            string need;
            switch (stage)
            {
                case CraftStage.Grind: need = "soak_session"; break;
                case CraftStage.Settle: need = "sieve_pass"; break;
                case CraftStage.Ferment: need = "settling_tank"; break;
                case CraftStage.Sheet: need = "ferment_vat"; break;
                case CraftStage.Steam: need = "sheet_run"; break;
                case CraftStage.Cut: need = "steam_run"; break;
                case CraftStage.SunDry: need = "cut_run"; break;
                default: return;
            }
            if (CountOf(need, batchId) <= 0)
            {
                throw new RuleBrokenException("上一道工序尚未录入，禁止跨道登记：" + stage);
            }
        }

        // 磨浆浓度低于沉淀浓度在物理上说不通，多半是串批或抄错行
        public static void CrossCheckBaume(double grindBaume, double settleBaume)
        {
            if (grindBaume > 0 && settleBaume > grindBaume + 0.8)
            {
                throw new RuleBrokenException("沉淀池波美度高于磨浆浆液 0.8°Bé 以上，疑似串批");
            }
        }
        public void NoteDuplicate(string batchNo)
        {
            double dup = _db.ScalarDouble("SELECT COUNT(*) FROM raw_batch WHERE batch_no=$n",
                CraftStore.P("$n", batchNo));
            if (dup > 0)
            {
                throw new RuleBrokenException("批次号已存在：" + batchNo);
            }
        }

        // 时间合理性：记录时间不得早于批次入库日，也不得晚于当前时刻一天以上
        public void CheckStamp(long batchId, DateTime stamp, string what)
        {
            double received = _db.ScalarDouble("SELECT julianday(received_on) FROM raw_batch WHERE id=$b",
                CraftStore.P("$b", batchId));
            if (received <= 0)
            {
                return;
            }
            double given = stamp.ToOADate() + 2415018.5 - 0.5;
            if (given < received - 0.001)
            {
                throw new RuleBrokenException(what + "时间早于该批入库日期，请核对日期");
            }
            if (stamp > DateTime.Now.AddDays(1))
            {
                throw new RuleBrokenException(what + "时间晚于当前时间，可能是设备时钟未同步");
            }
        }
    }
}
