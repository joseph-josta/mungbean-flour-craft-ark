using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Lvdoufen.Ark.Shell
{
    // 外壳窗体：左导航 + 右侧内容，登录通过后才装载页面
    public class MainWindowHost : Window
    {
        private readonly ArkBootstrapper _host;
        private readonly ContentControl _stage = new ContentControl();
        private readonly TextBlock _who = new TextBlock();

        public MainWindowHost(ArkBootstrapper host)
        {
            _host = host;
            Title = "绿豆粉非遗工艺数字化保护系统 V1.0";
            Width = 1360;
            Height = 860;
            MinWidth = 1180;
            MinHeight = 720;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = new SolidColorBrush(Color.FromRgb(0xF4, 0xF6, 0xEF));
            Content = Compose();
            Loaded += (s, e) => AskLogin();
        }

        private UIElement Compose()
        {
            var root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(196) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var rail = new StackPanel { Background = new SolidColorBrush(Color.FromRgb(0x2F, 0x41, 0x2C)) };
            rail.Children.Add(Brand());
            string[] entries = { "工作台", "传承人档案", "原料批次", "工序采集",
                                 "参数校验", "质检判定", "统计报表", "系统设置" };
            foreach (var name in entries)
            {
                var btn = new Button
                {
                    Content = name,
                    Height = 42,
                    Margin = new Thickness(10, 3, 10, 3),
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Padding = new Thickness(12, 0, 0, 0),
                    Foreground = Brushes.White,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Tag = name
                };
                btn.Click += NavClick;
                rail.Children.Add(btn);
            }
            Grid.SetColumn(rail, 0);
            root.Children.Add(rail);

            var body = new DockPanel { Margin = new Thickness(16) };
            DockPanel.SetDock(_who, Dock.Top);
            _who.Margin = new Thickness(0, 0, 0, 10);
            _who.HorizontalAlignment = HorizontalAlignment.Right;
            body.Children.Add(_who);
            body.Children.Add(_stage);
            Grid.SetColumn(body, 1);
            root.Children.Add(body);
            return root;
        }

        private UIElement Brand()
        {
            var sp = new StackPanel { Margin = new Thickness(16, 22, 16, 26) };
            sp.Children.Add(new TextBlock
            {
                Text = "绿豆粉非遗工艺",
                Foreground = new SolidColorBrush(Color.FromRgb(0xDF, 0xE8, 0xC8)),
                FontSize = 17,
                FontWeight = FontWeights.SemiBold
            });
            sp.Children.Add(new TextBlock
            {
                Text = "数字化保护系统  V1.0",
                Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xAD, 0x7E)),
                FontSize = 11,
                Margin = new Thickness(0, 4, 0, 0)
            });
            return sp;
        }

        private void AskLogin()
        {
            var gate = new LoginGate(_host.Store) { Owner = this };
            bool? ok = gate.ShowDialog();
            if (ok != true)
            {
                Close();
                return;
            }
            _who.Text = gate.OperatorName + "（" + gate.RoleName + "）";
            _host.Store.AppendAudit(gate.OperatorName, "登录", "shell", "进入主窗体");
        }

        private void NavClick(object sender, RoutedEventArgs e)
        {
            var tag = (sender as Button).Tag as string;
            _stage.Content = new TextBlock
            {
                Text = tag + "模块页面",
                FontSize = 14,
                Foreground = new SolidColorBrush(Color.FromRgb(0x44, 0x4B, 0x3C))
            };
        }
    }

    public class LoginGate : Window
    {
        public string OperatorName { get; private set; }
        public string RoleName { get; private set; }

        public LoginGate(Data.CraftStore store)
        {
            Title = "登录";
            Width = 420;
            Height = 340;
            WindowStyle = WindowStyle.ToolWindow;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            var user = new TextBox { Margin = new Thickness(0, 6, 0, 10), Height = 30 };
            var pwd = new PasswordBox { Margin = new Thickness(0, 6, 0, 16), Height = 30 };
            var tip = new TextBlock { Foreground = Brushes.Firebrick, Height = 18 };
            var go = new Button { Content = "登 录", Height = 36 };
            var panel = new StackPanel { Margin = new Thickness(38, 30, 38, 20) };
            panel.Children.Add(new TextBlock
            {
                Text = "绿豆粉非遗工艺数字化保护系统",
                FontSize = 15,
                TextWrapping = TextWrapping.Wrap
            });
            panel.Children.Add(new TextBlock { Text = "操作员账号", Margin = new Thickness(0, 18, 0, 0) });
            panel.Children.Add(user);
            panel.Children.Add(new TextBlock { Text = "口令" });
            panel.Children.Add(pwd);
            panel.Children.Add(tip);
            panel.Children.Add(go);
            Content = panel;

            go.Click += (s, e) =>
            {
                string role;
                if (!store.VerifyUser(user.Text.Trim(), pwd.Password, out role))
                {
                    tip.Text = "账号或口令不符";
                    return;
                }
                OperatorName = user.Text.Trim();
                RoleName = role;
                DialogResult = true;
            };
        }
    }
}
