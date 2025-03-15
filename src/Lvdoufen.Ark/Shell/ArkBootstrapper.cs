using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using Lvdoufen.Ark.Data;
using Lvdoufen.Ark.Logic;

namespace Lvdoufen.Ark.Shell
{
    // 进程入口：库路径、服务装配、未处理异常的兜底都在这
    public class ArkBootstrapper : Application
    {
        public CraftStore Store { get; private set; }
        public ArchiveService Archive { get; private set; }
        public BatchService Batches { get; private set; }
        public CalcDesk Calculator { get; private set; }
        public ReportService Reporter { get; private set; }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += Trap;

            string db = ResolveDbFile();
            Store = new CraftStore(db);
            Store.EnsureCreated();
            CraftBaseline.SeedIfEmpty(Store);
            InstallDefaultOperators();

            var guard = new CraftRuleGuard(Store);
            Archive = new ArchiveService(Store);
            Batches = new BatchService(Store, guard);
            Calculator = new CalcDesk(Store, guard);
            Reporter = new ReportService(Store, Calculator);

            var shell = new MainWindowHost(this);
            MainWindow = shell;
            shell.Show();
        }

        private void Trap(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            // 车间断网/断电重启后偶发锁库，提示重开即可，不弹堆栈吓人
            Store.AppendAudit("system", "异常", e.Exception.GetType().Name,
                e.Exception.Message ?? string.Empty);
            MessageBox.Show("操作未完成：" + e.Exception.Message + "\n记录已存入审计日志。",
                "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            e.Handled = true;
        }

        private static string ResolveDbFile()
        {
            string root = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LvdoufenArk");
            string overridePath = Environment.GetEnvironmentVariable("LVDOUFEN_ARK_DB");
            if (!string.IsNullOrWhiteSpace(overridePath))
            {
                root = Path.GetDirectoryName(overridePath);
            }
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(Path.Combine(root, "media"));
            return string.IsNullOrWhiteSpace(overridePath)
                ? Path.Combine(root, "ark_heritage.db")
                : overridePath;
        }

        private void InstallDefaultOperators()
        {
            if (Store.ScalarDouble("SELECT COUNT(*) FROM app_user") > 0)
            {
                return;
            }
            Store.UpsertUser("artisan", "Ld@2025", "工艺员");
            Store.UpsertUser("keeper", "Archive#25", "档案管理员");
            Store.UpsertUser("qa", "Qa2025!", "质检员");
            Store.UpsertUser("guest", "View@2025", "只读");
            Store.AppendAudit("system", "初始化", "app_user", "写入四个默认账号");
        }

        protected override void OnExit(ExitEventArgs e)
        {
            if (Store != null)
            {
                Store.Dispose();
            }
            base.OnExit(e);
        }
    }
}
