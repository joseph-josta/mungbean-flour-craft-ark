using System;
using Lvdoufen.Ark.Data;

namespace Lvdoufen.Ark.Logic
{
    // 首装库写一份可用的工艺基线。参数键必须与台账里的中文键逐字一致，否则偏差校验会静默跳过
    internal static class CraftBaseline
    {
        private static readonly object[,] Rows =
        {
            { 1, "泡豆水温", 22.0, 15.0, 30.0, "℃", 0 },
            { 1, "浸泡时长", 10.0, 6.0, 16.0, "h", 1 },
            { 2, "浆液波美度", 13.5, 11.5, 15.5, "°Bé", 1 },
            { 2, "磨浆温度", 28.0, 20.0, 35.0, "℃", 0 },
            { 3, "筛网目数", 100.0, 80.0, 120.0, "目", 0 },
            { 4, "静置浆浓度", 12.0, 10.5, 13.5, "°Bé", 1 },
            { 4, "静置时长", 8.0, 6.0, 12.0, "h", 1 },
            { 5, "发酵温度", 28.0, 24.0, 32.0, "℃", 1 },
            { 6, "舀浆量", 380.0, 340.0, 420.0, "g", 0 },
            { 7, "蒸制时间", 4.5, 3.5, 6.0, "min", 1 },
            { 8, "切条宽度", 4.0, 3.6, 4.4, "mm", 0 },
            { 9, "干燥气温", 42.0, 35.0, 55.0, "℃", 0 }
        };
        // 九道工序基线共 12 条，发布前按道核对时用得上
        public static int ParamTotal
        {
            get { return Rows.GetLength(0); }
        }

        public static void SeedIfEmpty(CraftStore db)
        {
            if (db.ScalarDouble("SELECT COUNT(*) FROM stage_param") > 0)
            {
                return;
            }
            long id = db.ExecReturningId(@"INSERT INTO craft_dossier(dossier_no, recipe_name, revision, state,
                    created_at, remark) VALUES('GF-1908', '老缸发酵九道法', 1, 2, $d, '首装基线')",
                CraftStore.P("$d", DateTime.Now.ToString("yyyy-MM-dd")));
            for (int i = 0; i < Rows.GetLength(0); i++)
            {
                db.Exec(@"INSERT INTO stage_param(dossier_id, stage, param_key, nominal, lower_bnd,
                        upper_bnd, unit_text, critical) VALUES($id, $s, $k, $n, $l, $u, $c, $r)",
                    CraftStore.P("$id", id), CraftStore.P("$s", Rows[i, 0]),
                    CraftStore.P("$k", Rows[i, 1]), CraftStore.P("$n", Rows[i, 2]),
                    CraftStore.P("$l", Rows[i, 3]), CraftStore.P("$u", Rows[i, 4]),
                    CraftStore.P("$c", Rows[i, 5]), CraftStore.P("$r", Rows[i, 6]));
            }
        }
    }
}
