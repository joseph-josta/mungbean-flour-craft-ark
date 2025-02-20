using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace Lvdoufen.Ark.Data
{
    // 单机库，一次只开一条连接；读写都用短事务，避免晾晒车间多台一体机抢锁
    public sealed class CraftStore : IDisposable
    {
        private readonly string _dbFile;
        private readonly string _connText;
        private SqliteConnection _live;
        private readonly object _gate = new object();

        public CraftStore(string dbFile)
        {
            _dbFile = dbFile;
            var b = new SqliteConnectionStringBuilder
            {
                DataSource = dbFile,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Pooling = false,
                DefaultTimeout = 12
            };
            _connText = b.ToString();
        }

        public string DbFilePath
        {
            get { return _dbFile; }
        }

        private SqliteConnection Conn()
        {
            if (_live == null || _live.State != System.Data.ConnectionState.Open)
            {
                string dir = Path.GetDirectoryName(_dbFile);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                _live = new SqliteConnection(_connText);
                _live.Open();
                using (var pragma = _live.CreateCommand())
                {
                    // WAL 之后断电重开也基本不丢工序记录
                    pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL;"
                        + " PRAGMA foreign_keys=ON;";
                    pragma.ExecuteNonQuery();
                }
            }
            return _live;
        }

        public void EnsureCreated()
        {
            lock (_gate)
            {
                var c = Conn();
                int cur = ScalarInt(c, "PRAGMA user_version;");
                var plan = new List<KeyValuePair<int, string[]>>
                {
                    new KeyValuePair<int, string[]>(1, SqliteSchema.PatchV1),
                    new KeyValuePair<int, string[]>(2, SqliteSchema.PatchV2),
                    new KeyValuePair<int, string[]>(3, SqliteSchema.PatchV3),
                    new KeyValuePair<int, string[]>(4, SqliteSchema.PatchV4)
                };

                foreach (var step in plan)
                {
                    if (step.Key <= cur)
                    {
                        continue;
                    }
                    using (var tx = c.BeginTransaction())
                    {
                        foreach (string ddl in step.Value)
                        {
                            using (var cmd = c.CreateCommand())
                            {
                                cmd.Transaction = tx;
                                cmd.CommandText = ddl;
                                cmd.ExecuteNonQuery();
                            }
                        }
                        tx.Commit();
                    }
                }
                if (cur < SqliteSchema.SchemaVersion)
                {
                    using (var cmd = c.CreateCommand())
                    {
                        cmd.CommandText = "PRAGMA user_version=" + SqliteSchema.SchemaVersion + ";";
                        cmd.ExecuteNonQuery();
                    }
                }
            }
        }

        private static int ScalarInt(SqliteConnection c, string sql)
        {
            using (var cmd = c.CreateCommand())
            {
                cmd.CommandText = sql;
                object v = cmd.ExecuteScalar();
                return v == null || v == DBNull.Value ? 0 : Convert.ToInt32(v);
            }
        }

        public int Exec(string sql, params SqliteParameter[] args)
        {
            lock (_gate)
            {
                using (var cmd = Conn().CreateCommand())
                {
                    cmd.CommandText = sql;
                    if (args != null && args.Length > 0)
                    {
                        cmd.Parameters.AddRange(args);
                    }
                    return cmd.ExecuteNonQuery();
                }
            }
        }

        public long ExecReturningId(string sql, params SqliteParameter[] args)
        {
            lock (_gate)
            {
                using (var cmd = Conn().CreateCommand())
                {
                    cmd.CommandText = sql + "; SELECT last_insert_rowid();";
                    if (args != null)
                    {
                        cmd.Parameters.AddRange(args);
                    }
                    object v = cmd.ExecuteScalar();
                    return v == null ? 0 : Convert.ToInt64(v);
                }
            }
        }

        public List<T> Query<T>(string sql, Func<SqliteDataReader, T> rowMap, params SqliteParameter[] args)
        {
            var bag = new List<T>();
            lock (_gate)
            {
                using (var cmd = Conn().CreateCommand())
                {
                    cmd.CommandText = sql;
                    if (args != null)
                    {
                        cmd.Parameters.AddRange(args);
                    }
                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            bag.Add(rowMap(r));
                        }
                    }
                }
            }
            return bag;
        }

        public double ScalarDouble(string sql, params SqliteParameter[] args)
        {
            lock (_gate)
            {
                using (var cmd = Conn().CreateCommand())
                {
                    cmd.CommandText = sql;
                    if (args != null)
                    {
                        cmd.Parameters.AddRange(args);
                    }
                    object v = cmd.ExecuteScalar();
                    if (v == null || v == DBNull.Value)
                    {
                        return 0;
                    }
                    return Convert.ToDouble(v);
                }
            }
        }
        public static SqliteParameter P(string name, object val)
        {
            return new SqliteParameter(name, val ?? DBNull.Value);
        }
        public string NextBatchNo(DateTime when)
        {
            string head = "MB-" + when.ToString("yyyyMMdd") + "-";
            double n = ScalarDouble("SELECT COUNT(*) FROM raw_batch WHERE batch_no LIKE $k || '%'",
                P("$k", head));
            return head + ((int)n + 1).ToString("00");
        }

        public void AppendAudit(string actor, string action, string target, string detail)
        {
            Exec(@"INSERT INTO audit_log(at_time, actor, action, target, detail)
                   VALUES($t, $a, $act, $tg, $d)",
                P("$t", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")),
                P("$a", actor), P("$act", action), P("$tg", target), P("$d", detail));
        }

        // 口令用 PBKDF2-SHA256 走 6 万次，盐值随用户存，换机器拷库也能验上
        public bool VerifyUser(string login, string pwd, out string role)
        {
            role = null;
            var rows = Query("SELECT pwd_hash, salt, role_name FROM app_user WHERE login=$l",
                r => new { H = r.GetString(0), S = r.GetString(1), R = r.GetString(2) },
                P("$l", login));
            if (rows.Count == 0)
            {
                return false;
            }
            var u = rows[0];
            byte[] salt = Convert.FromBase64String(u.S);
            string calc = HashPwd(pwd, salt);
            if (!CryptEq(calc, u.H))
            {
                return false;
            }
            role = u.R;
            Exec("UPDATE app_user SET last_seen=$t WHERE login=$l",
                P("$t", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")), P("$l", login));
            return true;
        }

        public void UpsertUser(string login, string pwd, string role)
        {
            byte[] salt = new byte[16];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(salt);
            }
            Exec(@"INSERT INTO app_user(login, pwd_hash, salt, role_name)
                   VALUES($l, $h, $s, $r)
                   ON CONFLICT(login) DO UPDATE SET pwd_hash=excluded.pwd_hash,
                     salt=excluded.salt, role_name=excluded.role_name",
                P("$l", login), P("$h", HashPwd(pwd, salt)),
                P("$s", Convert.ToBase64String(salt)), P("$r", role));
        }

        private static string HashPwd(string pwd, byte[] salt)
        {
            using (var k = new Rfc2898DeriveBytes(pwd, salt, 60000, HashAlgorithmName.SHA256))
            {
                return Convert.ToBase64String(k.GetBytes(32));
            }
        }

        private static bool CryptEq(string a, string b)
        {
            if (a == null || b == null || a.Length != b.Length)
            {
                return false;
            }
            int diff = 0;
            for (int i = 0; i < a.Length; i++)
            {
                diff |= a[i] ^ b[i];
            }
            return diff == 0;
        }
        public string BackupTo(string folder)
        {
            Directory.CreateDirectory(folder);
            string target = Path.Combine(folder, "ark-" + DateTime.Now.ToString("yyyyMMddHHmmss") + ".db");
            lock (_gate)
            {
                using (var cmd = Conn().CreateCommand())
                {
                    cmd.CommandText = "VACUUM INTO $p";
                    cmd.Parameters.Add(P("$p", target));
                    cmd.ExecuteNonQuery();
                }
            }
            return target;
        }

        public void Dispose()
        {
            if (_live != null)
            {
                _live.Dispose();
                _live = null;
            }
        }
    }
}
