using System;
using System.Drawing;
using System.Windows.Forms;
using WindowsFormsApp3.Forms.Controls.Settings;
using WindowsFormsApp3.Utils;
using WindowsFormsApp3.Services.Events;

namespace WindowsFormsApp3.Forms.Panels
{
    public partial class SettingsPanel : BasePanelControl
    {
        public override string PanelKey => "settings";
        public override string DisplayName => "综合设置";
        public override string IconName => "SettingOutlined";

        private AntdUI.Label _lblSaveStatus;
        private Panel _bottomPanel;

        public SettingsPanel()
        {
            InitializeComponent();
        }

        protected override void InitializePanel()
        {
            base.InitializePanel();
            
            // 在运行时绑定事件（设计器已创建控件）
            WireUpEvents();
            
            // 初始化主题编辑器
            InitializeThemeEditor();
            
            // 添加底部保存按钮面板
            CreateSaveButtonPanel();
        }
        
        /// <summary>
        /// 创建底部保存按钮面板
        /// </summary>
        private void CreateSaveButtonPanel()
        {
            _bottomPanel = new Panel
            {
                Name = "_bottomPanel",
                Height = 52,
                Dock = DockStyle.Bottom,
                BackColor = Color.White,
                Padding = new Padding(16, 8, 18, 8),
                Tag = "bottomPanel"
            };
            _bottomPanel.Paint += (s, e) =>
            {
                using (var pen = new Pen(Color.FromArgb(226, 232, 240), 1))
                {
                    e.Graphics.DrawLine(pen, 0, 0, _bottomPanel.Width, 0);
                }
            };

            _lblSaveStatus = new AntdUI.Label
            {
                Name = "_lblSaveStatus",
                Dock = DockStyle.Fill,
                Text = "● 修改任意设置后点击右侧「保存所有设置」即时生效",
                ForeColor = Color.FromArgb(100, 116, 139),
                Font = new Font("微软雅黑", 8.75F),
                TextAlign = ContentAlignment.MiddleLeft,
                Tag = "custom_muted"
            };

            var btnSaveAll = new AntdUI.Button
            {
                Name = "_btnSaveAllSettings",
                Text = "保存所有设置",
                Type = AntdUI.TTypeMini.Primary,
                Radius = 6,
                Size = new Size(142, 34),
                Dock = DockStyle.Right,
                Font = new Font("微软雅黑", 9F, FontStyle.Bold)
            };
            btnSaveAll.Click += (s, e) => SaveAllSettings();

            _bottomPanel.Controls.Add(_lblSaveStatus);
            _bottomPanel.Controls.Add(btnSaveAll);

            tabsMain.Dock = DockStyle.Fill;
            this.Controls.Add(_bottomPanel);
            _bottomPanel.SendToBack();
            tabsMain.BringToFront();
        }
        
        /// <summary>
        /// 绑定设置页面控件事件（运行时调用）
        /// </summary>
        private void WireUpEvents()
        {
            // Wire up Events
            settingsGeneral.SettingsSaved += SettingsGeneral_SettingsSaved;
        }

        /// <summary>
        /// 初始化主题编辑器
        /// </summary>
        private void InitializeThemeEditor()
        {
            try
            {
                var themeManager = Services.ServiceLocator.Instance.GetThemeManager();
                themeEditor.Initialize(themeManager);
                
                // 绑定主题改变事件
                themeEditor.ThemeChanged += (s, e) =>
                {
                    // 通知主窗体应用新主题
                    if (this.ParentForm is WindowsFormsApp3.Forms.Main.MainShellForm mainForm)
                    {
                        mainForm.ApplyCurrentTheme();
                    }
                };
            }
            catch (Exception ex)
            {
                LogHelper.Error("初始化主题编辑器失败", ex);
            }
        }

        private void SettingsGeneral_SettingsSaved(object sender, EventArgs e)
        {
             if (this.ParentForm is WindowsFormsApp3.Forms.Main.MainShellForm mainForm)
             {
                 mainForm.UpdateHotkeys();
             }
        }
        
        /// <summary>
        /// 保存所有分页的设置
        /// </summary>
        public void SaveAllSettings()
        {
            try
            {
                // 保存各个设置页面
                settingsGeneral?.SaveSettings();
                settingsRegex?.SaveSettings();
                settingsMaterial?.SaveSettings();
                settingsPath?.SaveSettings();
                settingsImposition?.SaveSettings();
                settingsEvent?.SaveSettings();
                settingsFontText?.SaveSettings();
                
                // 最后统一保存到文件
                AppSettings.Save();

                // 发布配置保存事件，通知各模块立即应用新设置
                try
                {
                    var eventBus = Services.ServiceLocator.Instance.GetEventBus();
                    eventBus?.Publish(new ConfigSavedEvent
                    {
                        ConfigKey = "AppSettings",
                        SavedItemsCount = 0,
                        ConfigFilePath = AppDataPathManager.ConfigFilePath
                    });
                }
                catch (Exception ex)
                {
                    LogHelper.Warn($"发布配置保存事件失败: {ex.Message}");
                }
                
                // 触发快捷键更新
                if (this.ParentForm is WindowsFormsApp3.Forms.Main.MainShellForm mainForm)
                {
                    mainForm.UpdateHotkeys();
                }
                
                if (_lblSaveStatus != null)
                {
                    _lblSaveStatus.Tag = "custom_style";
                    _lblSaveStatus.ForeColor = Color.FromArgb(4, 120, 87);
                    _lblSaveStatus.Text = $"✓ 已保存所有设置（{DateTime.Now:HH:mm:ss} 已同步生效）";
                }
            }
            catch (System.Exception ex)
            {
                LogHelper.Error("保存设置失败", ex);
                if (_lblSaveStatus != null)
                {
                    _lblSaveStatus.Tag = "custom_style";
                    _lblSaveStatus.ForeColor = Color.FromArgb(220, 38, 38);
                    _lblSaveStatus.Text = $"⚠ 保存失败: {ex.Message}";
                }
                MessageBox.Show($"保存失败: {ex.Message}", "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        
        public void NavigateToSection(string sectionKey)
        {
            if (string.IsNullOrEmpty(sectionKey)) return;

            switch (sectionKey.ToLower())
            {
                case "general":
                case "basic":
                    tabsMain.SelectedIndex = 0;
                    break;
                case "regex":
                    tabsMain.SelectedIndex = 1;
                    break;
                case "material":
                    tabsMain.SelectedIndex = 2;
                    break;
                case "path":
                case "export":
                    tabsMain.SelectedIndex = 3;
                    break;
                case "imposition":
                    tabsMain.SelectedIndex = 4;
                    break;
                case "event":
                    tabsMain.SelectedIndex = 5;
                    break;
                case "theme":
                    tabsMain.SelectedIndex = 6;
                    break;
                case "font":
                case "text":
                    tabsMain.SelectedIndex = 7;
                    break;
            }
        }

        private void settingsMaterial_Load(object sender, EventArgs e)
        {

        }

        private void settingsGeneral_Load(object sender, EventArgs e)
        {

        }
    }
}
