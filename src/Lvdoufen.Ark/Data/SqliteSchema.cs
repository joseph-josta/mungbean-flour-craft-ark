using System.Collections.Generic;

namespace Lvdoufen.Ark.Data
{
    // 建库语句集中放这里，升级时按 SchemaVersion 顺序打补丁，不做整库重建
    internal static class SqliteSchema
    {
        public const int SchemaVersion = 4;

        public static readonly string[] PatchV1 =
        {
            @"CREATE TABLE IF NOT EXISTS inheritor (
                id            INTEGER PRIMARY KEY AUTOINCREMENT,
                code          TEXT NOT NULL UNIQUE,
                full_name     TEXT NOT NULL,
                level_name    TEXT,
                birth_year    INTEGER,
                start_year    INTEGER,
                workshop      TEXT,
                lineage       TEXT,
                strong_stages TEXT,
                filed_on      TEXT NOT NULL,
                active        INTEGER NOT NULL DEFAULT 1)",
            @"CREATE TABLE IF NOT EXISTS oral_note (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                owner_id    INTEGER NOT NULL REFERENCES inheritor(id) ON DELETE CASCADE,
                recorded_at TEXT NOT NULL,
                duration_s  INTEGER,
                topic       TEXT,
                summary     TEXT,
                transcript  TEXT,
                verified    INTEGER NOT NULL DEFAULT 0)",
            @"CREATE TABLE IF NOT EXISTS media_ref (
                id        INTEGER PRIMARY KEY AUTOINCREMENT,
                owner_id  INTEGER NOT NULL REFERENCES inheritor(id) ON DELETE CASCADE,
                stage     INTEGER NOT NULL,
                kind      TEXT,
                rel_path  TEXT NOT NULL,
                length_s  REAL,
                checksum  TEXT)",
            @"CREATE TABLE IF NOT EXISTS craft_dossier (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                dossier_no  TEXT NOT NULL,
                recipe_name TEXT NOT NULL,
                revision    INTEGER NOT NULL DEFAULT 1,
                state       INTEGER NOT NULL DEFAULT 0,
                author_id   INTEGER REFERENCES inheritor(id),
                created_at  TEXT NOT NULL,
                released_at TEXT,
                remark      TEXT,
                UNIQUE(dossier_no, revision))",
            @"CREATE TABLE IF NOT EXISTS stage_param (
                id         INTEGER PRIMARY KEY AUTOINCREMENT,
                dossier_id INTEGER NOT NULL REFERENCES craft_dossier(id) ON DELETE CASCADE,
                stage      INTEGER NOT NULL,
                param_key  TEXT NOT NULL,
                nominal    REAL NOT NULL,
                lower_bnd  REAL NOT NULL,
                upper_bnd  REAL NOT NULL,
                unit_text  TEXT,
                critical   INTEGER NOT NULL DEFAULT 0,
                UNIQUE(dossier_id, stage, param_key))",
            "CREATE INDEX IF NOT EXISTS ix_param_dossier ON stage_param(dossier_id, stage)"
        };
        public static readonly string[] PatchV2 =
        {
            @"CREATE TABLE IF NOT EXISTS raw_batch (
                id           INTEGER PRIMARY KEY AUTOINCREMENT,
                batch_no     TEXT NOT NULL UNIQUE,
                variety      TEXT,
                origin_area  TEXT,
                harvest_year INTEGER,
                tgw_g        REAL,
                moisture_pct REAL NOT NULL,
                starch_dry   REAL NOT NULL,
                impurity_pct REAL,
                net_kg       REAL NOT NULL,
                received_on  TEXT NOT NULL,
                storage_bin  TEXT)",
            @"CREATE TABLE IF NOT EXISTS soak_session (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                batch_id    INTEGER NOT NULL REFERENCES raw_batch(id) ON DELETE CASCADE,
                start_at    TEXT NOT NULL,
                end_at      TEXT NOT NULL,
                bean_kg     REAL NOT NULL,
                water_kg    REAL NOT NULL,
                drained_kg  REAL,
                room_temp_c REAL)",
            @"CREATE TABLE IF NOT EXISTS soak_reading (
                id         INTEGER PRIMARY KEY AUTOINCREMENT,
                session_id INTEGER NOT NULL REFERENCES soak_session(id) ON DELETE CASCADE,
                at_time    TEXT NOT NULL,
                temp_c     REAL NOT NULL)",
            @"CREATE TABLE IF NOT EXISTS grind_run (
                id         INTEGER PRIMARY KEY AUTOINCREMENT,
                batch_id   INTEGER NOT NULL REFERENCES raw_batch(id) ON DELETE CASCADE,
                disc_gap   REAL,
                rotor_rpm  INTEGER,
                feed_kgh   REAL,
                slurry_kg  REAL NOT NULL,
                baume      REAL NOT NULL,
                slurry_tc  REAL,
                pass_count INTEGER,
                mill_code  TEXT)",
            @"CREATE TABLE IF NOT EXISTS sieve_pass (
                id             INTEGER PRIMARY KEY AUTOINCREMENT,
                batch_id       INTEGER NOT NULL REFERENCES raw_batch(id) ON DELETE CASCADE,
                mesh_micron    INTEGER NOT NULL,
                passed_kg      REAL NOT NULL,
                retained_kg    REAL NOT NULL,
                screen_changed INTEGER NOT NULL DEFAULT 0)",
            @"CREATE TABLE IF NOT EXISTS settling_tank (
                id         INTEGER PRIMARY KEY AUTOINCREMENT,
                batch_id   INTEGER NOT NULL REFERENCES raw_batch(id) ON DELETE CASCADE,
                tank_code  TEXT,
                fill_cm    REAL,
                baume      REAL,
                rest_hours REAL,
                ambient_c  REAL,
                cake_kg    REAL NOT NULL,
                turbidity  REAL,
                skimmed    INTEGER NOT NULL DEFAULT 0)"
        };
        public static readonly string[] PatchV3 =
        {
            @"CREATE TABLE IF NOT EXISTS ferment_vat (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                batch_id    INTEGER NOT NULL REFERENCES raw_batch(id) ON DELETE CASCADE,
                vat_code    TEXT,
                target_h    REAL NOT NULL,
                start_ph    REAL,
                end_ph      REAL,
                acidity_gpl REAL,
                insulation  REAL)",
            @"CREATE TABLE IF NOT EXISTS ferment_reading (
                id      INTEGER PRIMARY KEY AUTOINCREMENT,
                vat_id  INTEGER NOT NULL REFERENCES ferment_vat(id) ON DELETE CASCADE,
                at_time TEXT NOT NULL,
                temp_c  REAL NOT NULL,
                ph_val  REAL)",
            @"CREATE TABLE IF NOT EXISTS sheet_run (
                id         INTEGER PRIMARY KEY AUTOINCREMENT,
                batch_id   INTEGER NOT NULL REFERENCES raw_batch(id) ON DELETE CASCADE,
                pan_dia_cm REAL NOT NULL,
                ladle_g    REAL NOT NULL,
                pan_temp_c REAL,
                thick_mm   REAL,
                sheet_cnt  INTEGER,
                operator   TEXT)",
            @"CREATE TABLE IF NOT EXISTS steam_run (
                id        INTEGER PRIMARY KEY AUTOINCREMENT,
                batch_id  INTEGER NOT NULL REFERENCES raw_batch(id) ON DELETE CASCADE,
                steam_tc  REAL,
                minutes   REAL NOT NULL,
                layer_cnt INTEGER,
                rh_pct    REAL,
                mass_kg   REAL,
                steam_kg  REAL)",
            @"CREATE TABLE IF NOT EXISTS cut_run (
                id         INTEGER PRIMARY KEY AUTOINCREMENT,
                batch_id   INTEGER NOT NULL REFERENCES raw_batch(id) ON DELETE CASCADE,
                blade_mm   REAL NOT NULL,
                speed_mms  REAL,
                strip_len  REAL,
                broken_cnt INTEGER,
                total_cnt  INTEGER,
                widths_csv TEXT)"
        };
        public static readonly string[] PatchV4 =
        {
            @"CREATE TABLE IF NOT EXISTS dry_tray (
                id        INTEGER PRIMARY KEY AUTOINCREMENT,
                batch_id  INTEGER NOT NULL REFERENCES raw_batch(id) ON DELETE CASCADE,
                tray_no   TEXT,
                load_kgm2 REAL,
                air_tc    REAL,
                air_rh    REAL,
                sun_h     REAL,
                enter_at  TEXT,
                leave_at  TEXT,
                wet_kg    REAL NOT NULL,
                dry_kg    REAL NOT NULL,
                used_kiln INTEGER NOT NULL DEFAULT 0,
                kiln_kwh  REAL)",
            @"CREATE TABLE IF NOT EXISTS inspection_sheet (
                id         INTEGER PRIMARY KEY AUTOINCREMENT,
                batch_id   INTEGER NOT NULL REFERENCES raw_batch(id) ON DELETE CASCADE,
                sampled_at TEXT NOT NULL,
                moisture   REAL NOT NULL,
                ash        REAL,
                purity     REAL,
                broken     REAL,
                width_cv   REAL,
                color      INTEGER,
                verdict    TEXT,
                notes      TEXT,
                inspector  TEXT)",
            @"CREATE TABLE IF NOT EXISTS audit_log (
                id      INTEGER PRIMARY KEY AUTOINCREMENT,
                at_time TEXT NOT NULL,
                actor   TEXT,
                action  TEXT NOT NULL,
                target  TEXT,
                detail  TEXT)",
            @"CREATE TABLE IF NOT EXISTS app_user (
                id        INTEGER PRIMARY KEY AUTOINCREMENT,
                login     TEXT NOT NULL UNIQUE,
                pwd_hash  TEXT NOT NULL,
                salt      TEXT NOT NULL,
                role_name TEXT NOT NULL,
                last_seen TEXT)",
            "CREATE INDEX IF NOT EXISTS ix_ferment_batch ON ferment_vat(batch_id)",
            "CREATE INDEX IF NOT EXISTS ix_inspect_batch ON inspection_sheet(batch_id)",
            @"CREATE VIEW IF NOT EXISTS v_batch_yield AS
              SELECT b.id AS batch_id, b.batch_no, b.net_kg, t.dry_kg,
                     CASE WHEN b.net_kg > 0 THEN t.dry_kg * 100.0 / b.net_kg ELSE 0 END AS yield_pct
                FROM raw_batch b LEFT JOIN dry_tray t ON t.batch_id = b.id"
        };
    }
}
