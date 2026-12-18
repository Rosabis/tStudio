using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace AssetStudio.GUI;

partial class MainForm
{
    private static readonly Dictionary<string, string> translations = new()
        {
            ["Check for updates at startup"] = "启动时检查更新", ["Check for updates"] = "检查更新",
            ["Load Multiple Bundles"] = "加载多个资源包", ["Dont process full bundle"] = "只处理部分资源包",
            ["Decrypt file"] = "解密文件", ["Decrypt folder"] = "解密文件夹", ["FORCE GC"] = "回收内存",
            ["Skip container recovery"] = "跳过容器恢复", ["Skip building tree"] = "跳过构建层级树", ["forceLoadBundles"] = "强制加载资源包",
            ["Specify UnityCN Key"] = "设置 UnityCN 密钥", ["Specify AI version"] = "指定 AI 版本",
            ["Export selected objects (split) + selected AnimationClips"] = "分开导出所选对象和动画",
            ["Export selected objects (merge) + selected AnimationClips"] = "合并导出所选对象和动画",
            ["Export selected nodes (split)"] = "分开导出所选节点", ["Export selected nodes (split) + selected AnimationClips"] = "分开导出所选节点和动画",
            ["Animator + selected AnimationClips"] = "动画控制器与所选动画", ["Show error message"] = "显示错误消息",
            ["Export class structures"] = "导出类结构", ["Logged events"] = "记录的事件", ["All"] = "全部",
            ["Build Both Parallel "] = "并行构建两种索引", ["Build Both Parallel (test)"] = "并行构建两种索引（测试）",
            ["Build AssetMap"] = "生成资源索引", ["AssetMap Type"] = "索引类型", ["Load AI"] = "加载 AI", ["Load CABMap"] = "加载 CAB 索引",
            ["Copy text"] = "复制文本", ["Export selected assets"] = "导出所选资源", ["Export selected GO as Scene"] = "将所选对象导出为场景",
            ["Export Animator + selected AnimationClips"] = "导出动画控制器和所选动画", ["Go to scene hierarchy"] = "定位到场景层级", ["Show original file"] = "显示原始文件",
            ["Load AssetMap"] = "加载资源索引", ["Clear"] = "清空", ["Load Selected"] = "加载所选项", ["Export Selected"] = "导出所选项",
            ["UnityCNForm"] = "UnityCN 设置", ["Key"] = "密钥", ["Path"] = "路径", ["Source"] = "来源", ["SourceFile"] = "源文件",
            ["OK"] = "确定", ["Cancel"] = "取消", ["Remove"] = "移除", ["Add"] = "添加", ["Texture mapping options:"] = "纹理映射：",
            ["Selected unity type can:"] = "所选类型的操作：", ["Parse"] = "解析", ["UV mapping options:"] = "UV 映射：",
            ["Minimal AssetMap"] = "精简资源索引", ["Group exported assets by"] = "导出分组方式", ["Open folder after export"] = "导出后打开目录",
            ["Restore TextAsset extension name"] = "恢复文本资源扩展名", ["Convert AudioClip to WAV(PCM)"] = "将音频转换为 WAV (PCM)",
            ["Convert Texture2D"] = "转换纹理", ["Collect animations"] = "收集动画", ["Export materials"] = "导出材质",
            ["Export blendshape"] = "导出混合形状", ["Export animations"] = "导出动画", ["ScaleFactor"] = "缩放比例", ["FBXFormat"] = "FBX 格式",
            ["FBXVersion"] = "FBX 版本", ["BoneSize"] = "骨骼大小", ["Export skins"] = "导出蒙皮", ["FilterPrecision"] = "过滤精度",
            ["All nodes cast to bone"] = "节点转骨骼", ["Export all nodes"] = "导出全部节点", ["EulerFilter"] = "欧拉角过滤",
            ["Play"] = "播放", ["Stop"] = "停止", ["Pause"] = "暂停", ["Loop"] = "循环", ["Preview"] = "预览", ["Refresh"] = "刷新",
            ["GUI log"] = "界面日志", ["Select Blender scene"] = "选择 Blender 场景",
            ["File"] = "文件", ["Load file"] = "加载文件", ["Load folder"] = "加载文件夹",
            ["Extract file"] = "解包文件", ["Extract folder"] = "解包文件夹", ["Reset"] = "重置",
            ["Abort"] = "中止", ["Export Paths"] = "导出路径", ["Options"] = "选项", ["Dark mode"] = "深色模式",
            ["Keep original sprite size"] = "保留精灵原始尺寸",
            ["Display all assets"] = "显示全部资源", ["Enable preview"] = "启用预览", ["Enable model preview"] = "启用模型预览",
            ["Filter models only"] = "仅显示模型", ["Display asset information"] = "显示资源信息", ["Allow duplicates"] = "允许重复项",
            ["Enable resolve dependencies"] = "解析依赖", ["MeshLazyLoad"] = "延迟加载网格", ["Specify Game"] = "指定游戏",
            ["Specify Unity version"] = "指定 Unity 版本", ["Export options"] = "导出选项", ["Model"] = "模型",
            ["Export all objects (split)"] = "分开导出全部对象", ["Export selected objects (split)"] = "分开导出所选对象",
            ["Export selected objects (merge)"] = "合并导出所选对象", ["Export to Blender"] = "导出到 Blender",
            ["Export checked models as OBJ"] = "导出勾选模型为 OBJ",
            ["Export"] = "导出", ["All assets"] = "全部资源", ["Selected assets"] = "所选资源", ["Filtered assets"] = "筛选结果",
            ["Asset list to JSON"] = "导出资源列表为 JSON", ["Structured + JSON"] = "结构化导出 + JSON",
            ["Scene lightmaps"] = "场景光照贴图", ["Arknights character art / Spine"] = "明日方舟立绘 / Spine",
            ["Structured + XML"] = "结构化导出 + XML", ["Raw"] = "原始数据", ["Dump"] = "结构文本", ["Asset list to XML"] = "导出资源列表为 XML",
            ["Scene hierarchy"] = "场景层级", ["Filter Type"] = "类型筛选", ["Debug"] = "调试", ["Enable Console"] = "启用控制台",
            ["Clear Console"] = "清空控制台", ["Enable file logging"] = "写入日志文件", ["Misc."] = "工具", ["Help"] = "帮助",
            ["Build Map"] = "生成索引", ["Build Both"] = "生成两种索引", ["Clear Map"] = "清除索引", ["Asset Browser"] = "资源浏览器",
            ["Save serialized file as…"] = "序列化文件另存为…", ["Replace raw object and save as…"] = "替换原始对象并另存为…",
            ["Install Lua tools…"] = "安装 Lua 工具…", ["Load plugin…"] = "加载插件…", ["Disable plugins"] = "停用插件",
            ["Save type trees"] = "保存类型树", ["Load type trees"] = "加载类型树", ["Save object hashes"] = "保存对象哈希",
            ["Compare object hashes"] = "比较对象哈希", ["Open preview window"] = "打开独立预览窗口", ["Recent GUI messages"] = "最近的界面日志",
            ["Name"] = "名称", ["Container"] = "容器", ["Type"] = "类型", ["Size"] = "大小", ["Width"] = "宽度", ["Height"] = "高度", ["Format"] = "格式"
        };
    internal static string Caption(string original) => Properties.Settings.Default.ChineseUI && original != null
        ? translations.GetValueOrDefault(original, original) : original;

    internal static void LocalizeWindow(Form window)
    {
        var controls = new Dictionary<Control, string>();
        void CollectControls(Control parent)
        {
            if ((parent is ButtonBase or Label or GroupBox or TabPage || parent is Form && parent is not MainForm) && translations.ContainsKey(parent.Text))
                controls[parent] = parent.Text;
            foreach (Control child in parent.Controls) CollectControls(child);
        }
        CollectControls(window);
        void Apply(object sender, System.ComponentModel.PropertyChangedEventArgs args)
        {
            if (args != null && args.PropertyName != nameof(Properties.Settings.Default.ChineseUI)) return;
            foreach (var (control, original) in controls) control.Text = Caption(original);
            foreach (var grid in window.Controls.OfType<DataGridView>())
                foreach (DataGridViewColumn column in grid.Columns)
                    column.HeaderText = Caption(column.Name switch { "NameField" => "Name", "KeyField" => "Key", _ => column.Name });
        }
        Apply(null, null);
        Properties.Settings.Default.PropertyChanged += Apply;
        window.Disposed += (_, _) => Properties.Settings.Default.PropertyChanged -= Apply;
    }

    private void AddLanguageMenu()
    {
        var originals = new Dictionary<ToolStripItem, string>();
        void Collect(ToolStripItemCollection items)
        {
            foreach (ToolStripItem item in items)
            {
                if (item.Text != null && translations.ContainsKey(item.Text)) originals.Add(item, item.Text);
                if (item is ToolStripMenuItem menu && menu.HasDropDownItems && menu != filterTypeToolStripMenuItem)
                    Collect(menu.DropDownItems);
            }
        }
        Collect(menuStrip1.Items);
        Collect(contextMenuStrip1.Items);
        LocalizeWindow(this);
        var columns = new Dictionary<ColumnHeader, string>();
        foreach (ColumnHeader column in assetListView.Columns) columns.Add(column, column.Text);
        var chinese = new ToolStripMenuItem("简体中文 / Chinese") { Checked = Properties.Settings.Default.ChineseUI, CheckOnClick = true };
        optionsToolStripMenuItem.DropDownItems.Add(chinese);
        void Apply()
        {
            foreach (var (item, original) in originals) item.Text = chinese.Checked ? translations[original] : original;
            foreach (var (column, original) in columns) column.Text = chinese.Checked ? translations.GetValueOrDefault(original, original) : original;
            tabPage1.Text = chinese.Checked ? "场景层级" : "Scene Hierarchy";
            tabPage2.Text = chinese.Checked ? "资源列表" : "Asset List";
            tabPage3.Text = chinese.Checked ? "资源类型" : "Asset Classes";
        }
        chinese.CheckedChanged += (_, _) =>
        {
            Properties.Settings.Default.ChineseUI = chinese.Checked;
            Properties.Settings.Default.Save();
            Apply();
        };
        Apply();
    }
}
