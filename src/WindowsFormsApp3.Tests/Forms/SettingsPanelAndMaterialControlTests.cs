using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using WindowsFormsApp3.Forms.Controls.Settings;
using WindowsFormsApp3.Forms.Panels;
using WindowsFormsApp3.Services;
using WindowsFormsApp3.Utils;
using Xunit;

namespace WindowsFormsApp3.Tests.Forms
{
    public class SettingsPanelAndMaterialControlTests
    {
        public SettingsPanelAndMaterialControlTests()
        {
            if (!AppSettings.IsInitialized)
            {
                AppSettings.Initialize(new FileLogger(Path.Combine(Path.GetTempPath(), "SettingsPanelTests")));
            }
        }

        [UIFact]
        public void SettingsPanel_DefaultsToGeneralTab_AndNavigatesAllSectionsCleanly()
        {
            using var host = new Form { Width = 1060, Height = 720 };
            using var panel = new SettingsPanel { Dock = DockStyle.Fill };
            host.Controls.Add(panel);
            host.Show();
            Application.DoEvents();

            var tabs = Assert.IsType<AntdUI.Tabs>(Assert.Single(panel.Controls.Find("tabsMain", true)));
            Assert.Equal(0, tabs.SelectedIndex);
            Assert.NotEmpty(panel.Controls.Find("_lblSaveStatus", true));
            Assert.NotEmpty(panel.Controls.Find("_btnSaveAllSettings", true));

            string[] sections = { "general", "regex", "material", "path", "imposition", "event", "theme", "font" };
            foreach (string section in sections)
            {
                panel.NavigateToSection(section);
                Application.DoEvents();
            }

            // 模拟缩小到 900×640 主窗口的右侧可用区
            host.Size = new System.Drawing.Size(760, 610);
            Application.DoEvents();
            Assert.Equal(7, tabs.SelectedIndex);
        }

        [UIFact]
        public void SettingsMaterialControl_4x4Simulator_SupportsSwapInsertPromoteSearchAndEmptySave()
        {
            string backupMaterial = AppSettings.Material;
            string backupMaterials = AppSettings.Materials;
            string backupBleeds = AppSettings.TetBleedValues;
            var backupManagerList = MaterialManager.Instance.GetMaterials();

            try
            {
                string initial = string.Join(",", Enumerable.Range(1, 17).Select(i => $"材料{i}"));
                AppSettings.Material = initial;
                AppSettings.Materials = initial;
                AppSettings.TetBleedValues = "3,5,10";

                using var host = new Form { Width = 1080, Height = 640 };
                using var control = new SettingsMaterialControl { Dock = DockStyle.Fill };
                host.Controls.Add(control);
                host.Show();
                Application.DoEvents();

                var mat4x4 = Assert.IsType<TableLayoutPanel>(Assert.Single(control.Controls.Find("_mat4x4Table", true)));
                var moreFlow = Assert.IsType<FlowLayoutPanel>(Assert.Single(control.Controls.Find("_moreMaterialsFlow", true)));
                Assert.Equal(16, mat4x4.Controls.Count);
                Assert.Equal(2, moreFlow.Controls.Count);

                // 1. 互换模式：把第17项（索引16）换入第2格（索引1）
                control.ApplyDropReorder(16, "1", overrideSwapMode: true);
                Application.DoEvents();
                Assert.Contains("材料17", GetChildTexts(mat4x4.Controls.Find("_matSlot_2", true).Single()));
                Assert.Contains("材料2", GetChildTexts(moreFlow.Controls.Find("_matMoreChip_17", true).Single()));

                // 2. 插入顺延模式：把第1位插到第3位（下标2）
                control.ApplyDropReorder(0, "2", overrideSwapMode: false);
                Application.DoEvents();
                Assert.Contains("材料17", GetChildTexts(mat4x4.Controls.Find("_matSlot_1", true).Single()));
                Assert.Contains("材料1", GetChildTexts(mat4x4.Controls.Find("_matSlot_3", true).Single()));

                // 3. 拖到右下角第16格「更多材料」：放入第16位下拉区
                control.ApplyDropReorder(0, "more-slot");
                Application.DoEvents();
                Assert.Contains("材料17", GetChildTexts(moreFlow.Controls.Find("_matMoreChip_16", true).Single()));

                // 4. 点「↑15」升入前15格
                var btnPromote = Assert.Single(control.Controls.Find("_btnPromoteMat_17", true));
                InvokeClick(btnPromote);
                Application.DoEvents();
                Assert.Contains("材料2", GetChildTexts(mat4x4.Controls.Find("_matSlot_15", true).Single()));

                // 5. 添加新出血值 + 保存并验证 Material 与 Materials 同步更新
                var txtBleed = Assert.IsType<AntdUI.Input>(Assert.Single(control.Controls.Find("_txtNewBleed", true)));
                var btnAddBleed = Assert.IsType<AntdUI.Button>(Assert.Single(control.Controls.Find("_btnAddBleed", true)));
                txtBleed.Text = "2.5";
                InvokeClick(btnAddBleed);
                Application.DoEvents();

                control.SaveSettings();
                Assert.Equal(AppSettings.Material, AppSettings.Materials);
                Assert.Contains("2.5", AppSettings.TetBleedValues);
                Assert.Equal(17, MaterialManager.Instance.GetMaterials().Count);

                // 6. 验证全部清空后保存，不会像旧版那样静默保留旧数据
                var txtBatch = Assert.IsType<AntdUI.Input>(Assert.Single(control.Controls.Find("_txtBatchMaterials", true)));
                var btnBatchReplace = Assert.IsType<AntdUI.Button>(Assert.Single(control.Controls.Find("_btnBatchReplace", true)));
                txtBatch.Text = string.Empty;
                InvokeClick(btnBatchReplace);
                control.SaveSettings();

                Assert.Equal(string.Empty, AppSettings.Material);
                Assert.Equal(string.Empty, AppSettings.Materials);
                Assert.Empty(MaterialManager.Instance.GetMaterials());
            }
            finally
            {
                AppSettings.Material = backupMaterial;
                AppSettings.Materials = backupMaterials;
                AppSettings.TetBleedValues = backupBleeds;
                MaterialManager.Instance.SetMaterials(backupManagerList);
            }
        }

        [UIFact]
        public void SettingsMaterialControl_ResponsiveColumns_SwitchAtSmallWindowWidth()
        {
            using var host = new Form { Width = 1080, Height = 640 };
            using var control = new SettingsMaterialControl { Dock = DockStyle.Fill };
            host.Controls.Add(control);
            host.Show();
            Application.DoEvents();

            var mainLayout = Assert.IsType<TableLayoutPanel>(Assert.Single(control.Controls.Find("_mainLayout", true)));
            Assert.Equal(2, mainLayout.ColumnCount);

            // 切换到 900×640 最小窗口时的内容宽度（约 760px）
            host.Width = 760;
            Application.DoEvents();
            Assert.Equal(1, mainLayout.ColumnCount);

            host.Width = 1080;
            Application.DoEvents();
            Assert.Equal(2, mainLayout.ColumnCount);
        }

        [UIFact]
        public void SettingsMaterialControl_MultiRowMoreDrawer_AndShapeLabels_RenderUnclipped()
        {
            string backupMaterial = AppSettings.Material;
            string backupMaterials = AppSettings.Materials;
            string backupBleeds = AppSettings.TetBleedValues;
            var backupManagerList = MaterialManager.Instance.GetMaterials();

            try
            {
                string initial = string.Join(",", Enumerable.Range(1, 27).Select(i => $"mat{i}"));
                AppSettings.Material = initial;
                AppSettings.Materials = initial;
                AppSettings.TetBleedValues = "2,1.5,3,0,1";

                using var host = new Form { Width = 1080, Height = 720 };
                using var control = new SettingsMaterialControl { Dock = DockStyle.Fill };
                host.Controls.Add(control);
                host.Show();
                host.Refresh();
                Application.DoEvents();

                var moreDrawer = Assert.Single(control.Controls.Find("_moreDrawerPanel", true));
                var moreFlow = Assert.IsType<FlowLayoutPanel>(Assert.Single(control.Controls.Find("_moreMaterialsFlow", true)));
                Assert.Equal(12, moreFlow.Controls.Count);
                Assert.True(moreFlow.Height > 70, $"更多材料流式区应多行展开，当前高度={moreFlow.Height}");
                Assert.True(moreDrawer.Height > 80, $"更多材料抽屉应包住多行卡片，当前高度={moreDrawer.Height}");

                foreach (string name in new[] { "lblShapeZero", "lblShapeRound", "lblShapeEllipse", "lblShapeCircle" })
                {
                    var lbl = Assert.Single(control.Controls.Find(name, true));
                    Assert.True(lbl.Visible, $"{name} 应该可见");
                    Assert.True(lbl.Height >= 15, $"{name} 高度应>=15，当前={lbl.Height}");
                    Assert.False(string.IsNullOrWhiteSpace(lbl.Text));
                }
            }
            finally
            {
                AppSettings.Material = backupMaterial;
                AppSettings.Materials = backupMaterials;
                AppSettings.TetBleedValues = backupBleeds;
                MaterialManager.Instance.SetMaterials(backupManagerList);
            }
        }

        private static string GetChildTexts(Control parent)
        {
            return string.Join("|", parent.Controls.Cast<Control>().Select(c => c.Text));
        }

        private static void InvokeClick(Control control)
        {
            var onClick = typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic);
            onClick.Invoke(control, new object[] { EventArgs.Empty });
        }
    }
}
