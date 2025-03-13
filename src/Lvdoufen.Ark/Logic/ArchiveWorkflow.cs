using System;
using System.Collections.Generic;
using Lvdoufen.Ark.Contracts;
using Lvdoufen.Ark.Data;
using Lvdoufen.Ark.Models;

namespace Lvdoufen.Ark.Logic
{
    // 档案侧：传承人、口述、影像，以及工艺版本的状态流转
    public class ArchiveService : IArchiveWorkspace
    {
        private readonly CraftStore _db;

        public ArchiveService(CraftStore db)
        {
            _db = db;
        }

        public Envelope<InheritorProfile> SaveProfile(InheritorProfile profile)
        {
            if (string.IsNullOrWhiteSpace(profile.Code) || string.IsNullOrWhiteSpace(profile.FullName))
            {
                return Envelope<InheritorProfile>.Fail(3101, "编号与姓名不能为空");
            }
            if (profile.StartYear > 0 && profile.BirthYear > 0 && profile.StartYear <= profile.BirthYear)
            {
                return Envelope<InheritorProfile>.Fail(3102, "从艺年份应晚于出生年份");
            }
            double exists = _db.ScalarDouble("SELECT COUNT(*) FROM inheritor WHERE code=$c AND id<>$i",
                CraftStore.P("$c", profile.Code), CraftStore.P("$i", profile.Id));
            if (exists > 0)
            {
                return Envelope<InheritorProfile>.Fail(3103, "传承人编号重复：" + profile.Code);
            }
            string stages = profile.StrongStages == null ? "" : string.Join(",", profile.StrongStages);
            if (profile.Id <= 0)
            {
                profile.Id = _db.ExecReturningId(@"INSERT INTO inheritor(code, full_name, level_name, birth_year,
                        start_year, workshop, lineage, strong_stages, filed_on, active)
                    VALUES($c, $n, $l, $b, $s, $w, $g, $st, $f, $a)",
                    CraftStore.P("$c", profile.Code), CraftStore.P("$n", profile.FullName),
                    CraftStore.P("$l", profile.LevelName), CraftStore.P("$b", profile.BirthYear),
                    CraftStore.P("$s", profile.StartYear), CraftStore.P("$w", profile.WorkshopLabel),
                    CraftStore.P("$g", profile.Lineage), CraftStore.P("$st", stages),
                    CraftStore.P("$f", profile.FiledOn.ToString("yyyy-MM-dd")),
                    CraftStore.P("$a", profile.Active ? 1 : 0));
            }
            else
            {
                _db.Exec(@"UPDATE inheritor SET full_name=$n, level_name=$l, birth_year=$b, start_year=$s,
                        workshop=$w, lineage=$g, strong_stages=$st, active=$a WHERE id=$i",
                    CraftStore.P("$n", profile.FullName), CraftStore.P("$l", profile.LevelName),
                    CraftStore.P("$b", profile.BirthYear), CraftStore.P("$s", profile.StartYear),
                    CraftStore.P("$w", profile.WorkshopLabel), CraftStore.P("$g", profile.Lineage),
                    CraftStore.P("$st", stages), CraftStore.P("$a", profile.Active ? 1 : 0),
                    CraftStore.P("$i", profile.Id));
            }
            _db.AppendAudit("archivist", "保存传承人", profile.Code, profile.FullName);
            return Envelope<InheritorProfile>.Ok(profile, "档案已保存");
        }

        public Envelope<List<InheritorProfile>> SearchProfiles(string keyword, bool onlyActive)
        {
            string where = "WHERE 1=1";
            if (onlyActive)
            {
                where += " AND active=1";
            }
            if (!string.IsNullOrWhiteSpace(keyword))
            {
                where += " AND (full_name LIKE $k OR code LIKE $k OR lineage LIKE $k)";
            }
            var rows = _db.Query("SELECT id, code, full_name, level_name, start_year, birth_year, workshop," +
                " strong_stages, filed_on, active FROM inheritor " + where + " ORDER BY start_year",
                r => new InheritorProfile
                {
                    Id = r.GetInt64(0),
                    Code = r.GetString(1),
                    FullName = r.GetString(2),
                    LevelName = r.IsDBNull(3) ? "" : r.GetString(3),
                    StartYear = r.IsDBNull(4) ? 0 : r.GetInt32(4),
                    BirthYear = r.IsDBNull(5) ? 0 : r.GetInt32(5),
                    WorkshopLabel = r.IsDBNull(6) ? "" : r.GetString(6),
                    StrongStages = r.IsDBNull(7) || r.GetString(7).Length == 0
                        ? new string[0] : r.GetString(7).Split(','),
                    FiledOn = DateTime.Parse(r.GetString(8)),
                    Active = r.GetInt32(9) == 1
                }, CraftStore.P("$k", "%" + (keyword ?? "") + "%"));
            return Envelope<List<InheritorProfile>>.Ok(rows);
        }

        public Envelope<OralNote> AddOralNote(OralNote note)
        {
            if (note.DurationSec < 30)
            {
                return Envelope<OralNote>.Fail(3201, "录音短于 30 秒，不作为口述材料归档");
            }
            note.Id = _db.ExecReturningId(@"INSERT INTO oral_note(owner_id, recorded_at, duration_s, topic,
                    summary, transcript, verified) VALUES($o, $t, $d, $tp, $s, $tr, 0)",
                CraftStore.P("$o", note.OwnerId),
                CraftStore.P("$t", note.RecordedAt.ToString("yyyy-MM-dd HH:mm")),
                CraftStore.P("$d", note.DurationSec), CraftStore.P("$tp", note.Topic),
                CraftStore.P("$s", note.Summary), CraftStore.P("$tr", note.TranscriptPath));
            return Envelope<OralNote>.Ok(note, "口述记录已归档");
        }

        public Envelope<List<OralNote>> NotesOf(long ownerId)
        {
            var rows = _db.Query(@"SELECT id, recorded_at, duration_s, topic, summary, transcript, verified
                                   FROM oral_note WHERE owner_id=$o ORDER BY recorded_at DESC",
                r => new OralNote
                {
                    Id = r.GetInt64(0),
                    OwnerId = ownerId,
                    RecordedAt = DateTime.Parse(r.GetString(1)),
                    DurationSec = r.IsDBNull(2) ? 0 : r.GetInt32(2),
                    Topic = r.IsDBNull(3) ? "" : r.GetString(3),
                    Summary = r.IsDBNull(4) ? "" : r.GetString(4),
                    TranscriptPath = r.IsDBNull(5) ? "" : r.GetString(5),
                    Verified = r.GetInt32(6) == 1
                }, CraftStore.P("$o", ownerId));
            return Envelope<List<OralNote>>.Ok(rows);
        }

        public Envelope<MediaRef> AttachMedia(MediaRef media)
        {
            media.Id = _db.ExecReturningId(@"INSERT INTO media_ref(owner_id, stage, kind, rel_path, length_s, checksum)
                    VALUES($o, $s, $k, $p, $l, $h)",
                CraftStore.P("$o", media.OwnerId), CraftStore.P("$s", (int)media.Stage),
                CraftStore.P("$k", media.Kind), CraftStore.P("$p", media.RelativePath),
                CraftStore.P("$l", media.LengthSec), CraftStore.P("$h", media.Checksum));
            return Envelope<MediaRef>.Ok(media, "影像索引已登记");
        }

        public Envelope<List<CraftDossier>> DossierHistory(string dossierNo)
        {
            var rows = _db.Query(@"SELECT id, dossier_no, recipe_name, revision, state, created_at,
                                          released_at, remark
                                   FROM craft_dossier WHERE dossier_no=$d ORDER BY revision DESC",
                r => new CraftDossier
                {
                    Id = r.GetInt64(0),
                    DossierNo = r.GetString(1),
                    RecipeName = r.GetString(2),
                    Revision = r.GetInt32(3),
                    State = (DossierState)r.GetInt32(4),
                    CreatedAt = DateTime.Parse(r.GetString(5)),
                    ReleasedAt = r.IsDBNull(6) ? (DateTime?)null : DateTime.Parse(r.GetString(6)),
                    Remark = r.IsDBNull(7) ? "" : r.GetString(7)
                }, CraftStore.P("$d", dossierNo));
            return Envelope<List<CraftDossier>>.Ok(rows);
        }

        // 发布前三件事：状态对不对、九道工序是否都有参数、旧版本要不要让位
        public Envelope<CraftDossier> PublishDossier(DossierPublishRequest req)
        {
            var rows = _db.Query(@"SELECT dossier_no, revision, state FROM craft_dossier WHERE id=$i",
                r => new { No = r.GetString(0), Rev = r.GetInt32(1), State = r.GetInt32(2) },
                CraftStore.P("$i", req.DossierId));
            if (rows.Count == 0)
            {
                return Envelope<CraftDossier>.Fail(3301, "工艺档案不存在");
            }
            var head = rows[0];
            if (head.State >= (int)DossierState.Released)
            {
                return Envelope<CraftDossier>.Fail(3302, "该版本已发布，如需调整请建新版本");
            }
            int stagesCovered = (int)_db.ScalarDouble(
                "SELECT COUNT(DISTINCT stage) FROM stage_param WHERE dossier_id=$i",
                CraftStore.P("$i", req.DossierId));
            if (stagesCovered < 9)
            {
                return Envelope<CraftDossier>.Fail(3303,
                    "九道工序只覆盖了 " + stagesCovered + " 道，参数不全不予发布");
            }
            if (string.IsNullOrWhiteSpace(req.Approver))
            {
                return Envelope<CraftDossier>.Fail(3304, "缺少审核人");
            }

            string stamp = (req.EffectiveFrom ?? DateTime.Now).ToString("yyyy-MM-dd HH:mm");
            _db.Exec(@"UPDATE craft_dossier SET state=3
                        WHERE dossier_no=$n AND revision<>$r AND state=2",
                CraftStore.P("$n", head.No), CraftStore.P("$r", head.Rev));
            _db.Exec("UPDATE craft_dossier SET state=2, released_at=$t WHERE id=$i",
                CraftStore.P("$t", stamp), CraftStore.P("$i", req.DossierId));
            _db.AppendAudit(req.Approver, "发布工艺版本", head.No + " R" + head.Rev,
                "生效 " + stamp + "，基线参数 " + CraftBaseline.ParamTotal + " 条");

            var back = new CraftDossier
            {
                Id = req.DossierId,
                DossierNo = head.No,
                Revision = head.Rev,
                State = DossierState.Released,
                ReleasedAt = DateTime.Parse(stamp)
            };
            return Envelope<CraftDossier>.Ok(back, "版本 R" + head.Rev + " 已生效");
        }
    }
}
