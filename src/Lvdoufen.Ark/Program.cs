using System;

namespace Lvdoufen.Ark
{
    // 外壳入口：界面在 Shell 里，九道工序的换算与校验在 Logic 里
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            if (args != null && args.Length > 0 && args[0] == "--selftest")
            {
                // 车间装机后先用它跑一遍建库，确认库文件与九道基线能写进去
                using (var store = new Data.CraftStore("ark_heritage.db"))
                {
                    store.EnsureCreated();
                    Logic.CraftBaseline.SeedIfEmpty(store);
                    Console.WriteLine("基线参数 " + Logic.CraftBaseline.ParamTotal + " 条，库已就绪");
                }
                return;
            }
            var host = new Shell.ArkBootstrapper();
            host.Run();
        }
    }
}
