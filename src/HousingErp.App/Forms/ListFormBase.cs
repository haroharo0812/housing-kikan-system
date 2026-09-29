using HousingErp.Core.Services;

namespace HousingErp.App.Forms;

/// <summary>
/// 一覧画面の土台。
///
/// どの業務でも「絞り込み条件 → 一覧 → 選んで編集」という形は同じなので、
/// ツールバー・検索条件・グリッド・件数表示をここでまとめて用意する。
/// 各画面は列の定義と読み込み処理だけを書けばよい。
/// </summary>
public abstract class ListFormBase : Form
{
    protected readonly AppServices App = AppServices.Current;

    private readonly ToolStrip _toolbar = new()
    {
        GripStyle = ToolStripGripStyle.Hidden,
        RenderMode = ToolStripRenderMode.System,
        ImageScalingSize = new Size(16, 16),
    };

    private readonly FlowLayoutPanel _filters = new()
    {
        Dock = DockStyle.Top,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Padding = new Padding(8, 6, 8, 6),
        BackColor = Ui.AccentLight,
        WrapContents = true,
    };

    private readonly StatusStrip _status = new();
    private readonly ToolStripStatusLabel _statusLabel = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label _title = new() { Dock = DockStyle.Top, Height = 34, Padding = new Padding(10, 6, 0, 0) };

    protected DataGridView Grid { get; } = new()
    {
        Dock = DockStyle.Fill,
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        ReadOnly = true,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        MultiSelect = false,
        AutoGenerateColumns = false,
        RowHeadersVisible = false,
        BorderStyle = BorderStyle.None,
        BackgroundColor = Color.White,
        EnableHeadersVisualStyles = false,
        AllowUserToResizeRows = false,
    };

    /// <summary>この画面に対応する機能コード。編集権限の判定に使う。</summary>
    protected string FeatureCode { get; }

    protected bool CanEdit => App.Auth.CanEdit(FeatureCode);

    protected ListFormBase(string featureCode, string title)
    {
        FeatureCode = featureCode;
        Text = title;
        FormBorderStyle = FormBorderStyle.None;
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        Font = Ui.Body;

        _title.Text = title;
        _title.Font = Ui.Heading;
        _title.ForeColor = Ui.Accent;

        _status.Items.Add(_statusLabel);
        _status.SizingGrip = false;

        Grid.ColumnHeadersDefaultCellStyle.BackColor = Ui.AccentLight;
        Grid.ColumnHeadersDefaultCellStyle.Font = Ui.SubHeading;
        Grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 4, 4, 4);
        Grid.ColumnHeadersHeight = 30;
        Grid.AlternatingRowsDefaultCellStyle.BackColor = Ui.GridAlt;
        Grid.DefaultCellStyle.SelectionBackColor = Ui.Accent;
        Grid.DefaultCellStyle.Padding = new Padding(3, 2, 3, 2);
        Grid.RowTemplate.Height = 26;
        Grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) OnEditSelected(); };
        Grid.DataBindingComplete += (_, _) => AfterBind();

        var host = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8, 0, 8, 0) };
        host.Controls.Add(Grid);

        Controls.Add(host);
        Controls.Add(_filters);
        Controls.Add(_toolbar);
        Controls.Add(_title);
        Controls.Add(_status);

        _toolbar.Dock = DockStyle.Top;
        Load += (_, _) => SafeReload();
    }

    /*----------------------------------------------------------------
     * ツールバー
     *--------------------------------------------------------------*/

    /// <summary>ツールバーにボタンを足す。requireEdit を付けると、編集権限が無い利用者には無効になる。</summary>
    protected ToolStripButton AddButton(string text, EventHandler onClick, bool requireEdit = false)
    {
        var button = new ToolStripButton(text) { DisplayStyle = ToolStripItemDisplayStyle.Text, Padding = new Padding(6, 2, 6, 2) };
        button.Click += onClick;
        if (requireEdit && !CanEdit)
        {
            button.Enabled = false;
            button.ToolTipText = "この機能を編集する権限がありません。";
        }
        _toolbar.Items.Add(button);
        return button;
    }

    protected void AddSeparator() => _toolbar.Items.Add(new ToolStripSeparator());

    /// <summary>既定のボタン (更新・CSV出力) を並べる。画面ごとの独自ボタンの後に呼ぶ。</summary>
    protected void AddStandardButtons()
    {
        AddSeparator();
        AddButton("再読み込み", (_, _) => SafeReload());
        AddButton("CSV出力", (_, _) => ExportCsv());
    }

    /*----------------------------------------------------------------
     * 検索条件
     *--------------------------------------------------------------*/

    protected ComboBox AddFilterCombo(string label, IEnumerable<Ui.Choice> choices, int width = 160,
                                      EventHandler? onChanged = null)
    {
        AddFilterLabel(label);
        var combo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = width,
            Margin = new Padding(0, 0, 12, 0),
        };
        combo.Items.AddRange(choices.Cast<object>().ToArray());
        if (combo.Items.Count > 0) combo.SelectedIndex = 0;
        combo.SelectedIndexChanged += onChanged ?? ((_, _) => SafeReload());
        _filters.Controls.Add(combo);
        return combo;
    }

    protected TextBox AddFilterText(string label, int width = 180)
    {
        AddFilterLabel(label);
        var text = new TextBox { Width = width, Margin = new Padding(0, 0, 12, 0) };
        text.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            SafeReload();
        };
        _filters.Controls.Add(text);
        return text;
    }

    protected DateTimePicker AddFilterDate(string label, DateTime? value = null, int width = 120)
    {
        AddFilterLabel(label);
        var picker = new DateTimePicker
        {
            Format = DateTimePickerFormat.Short,
            Width = width,
            Margin = new Padding(0, 0, 12, 0),
            ShowCheckBox = true,
            Checked = value.HasValue,
            Value = value ?? DateTime.Today,
        };
        picker.ValueChanged += (_, _) => SafeReload();
        _filters.Controls.Add(picker);
        return picker;
    }

    protected CheckBox AddFilterCheck(string label, bool value = false)
    {
        var check = new CheckBox
        {
            Text = label,
            AutoSize = true,
            Checked = value,
            Margin = new Padding(0, 4, 12, 0),
        };
        check.CheckedChanged += (_, _) => SafeReload();
        _filters.Controls.Add(check);
        return check;
    }

    protected void AddFilterButton(string text, EventHandler onClick)
    {
        var button = new Button { Text = text, AutoSize = true, Margin = new Padding(0, 1, 12, 0) };
        button.Click += onClick;
        _filters.Controls.Add(button);
    }

    private void AddFilterLabel(string label) =>
        _filters.Controls.Add(new Label
        {
            Text = label,
            AutoSize = true,
            Margin = new Padding(0, 6, 4, 0),
            ForeColor = Ui.Muted,
        });

    /// <summary>コンボボックスで選ばれているコード。「(すべて)」なら null。</summary>
    protected static string? Value(ComboBox combo) =>
        combo.SelectedItem is Ui.Choice c && !string.IsNullOrEmpty(c.Value) ? c.Value : null;

    protected static DateTime? Value(DateTimePicker picker) => picker.Checked ? picker.Value.Date : null;

    protected static string? Value(TextBox text) =>
        string.IsNullOrWhiteSpace(text.Text) ? null : text.Text.Trim();

    /*----------------------------------------------------------------
     * 一覧
     *--------------------------------------------------------------*/

    /// <summary>列を足す。format は "#,##0" や "yyyy/MM/dd" のような書式。</summary>
    protected DataGridViewColumn AddColumn(string header, string property, int width,
                                           string? format = null, bool alignRight = false)
    {
        var column = new DataGridViewTextBoxColumn
        {
            HeaderText = header,
            DataPropertyName = property,
            Name = property,
            Width = width,
            SortMode = DataGridViewColumnSortMode.Automatic,
        };
        if (format is not null) column.DefaultCellStyle.Format = format;
        if (alignRight) column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        Grid.Columns.Add(column);
        return column;
    }

    protected DataGridViewColumn AddMoneyColumn(string header, string property, int width = 110) =>
        AddColumn(header, property, width, "#,##0", alignRight: true);

    protected DataGridViewColumn AddDateColumn(string header, string property, int width = 95) =>
        AddColumn(header, property, width, "yyyy/MM/dd");

    /// <summary>グリッドに一覧を流し込み、件数を表示する。</summary>
    protected void Bind<T>(IReadOnlyList<T> rows, string? note = null)
    {
        Grid.DataSource = rows.ToList();
        _statusLabel.Text = note is null ? $"{rows.Count:N0} 件" : $"{rows.Count:N0} 件   {note}";
    }

    protected void SetStatus(string text) => _statusLabel.Text = text;

    /// <summary>選択されている行の元データ。</summary>
    protected T? Selected<T>() where T : class =>
        Grid.CurrentRow?.DataBoundItem as T;

    /// <summary>行ごとの色付けなど、データ流し込み後の仕上げ。</summary>
    protected virtual void AfterBind() { }

    /// <summary>行の背景色を条件で塗る。期限超過や予算超過を目立たせるために使う。</summary>
    protected void HighlightRows<T>(Func<T, bool> isAlert) where T : class
    {
        foreach (DataGridViewRow row in Grid.Rows)
        {
            if (row.DataBoundItem is not T item) continue;
            if (isAlert(item))
            {
                row.DefaultCellStyle.BackColor = Ui.AlertBack;
                row.DefaultCellStyle.ForeColor = Ui.Alert;
            }
        }
    }

    /*----------------------------------------------------------------
     * 読み込みと操作
     *--------------------------------------------------------------*/

    protected abstract void LoadData();

    /// <summary>新規作成。画面ごとに実装する。</summary>
    protected virtual void OnNew() { }

    /// <summary>選択行の編集。画面ごとに実装する。</summary>
    protected virtual void OnEditSelected() { }

    /// <summary>読み込み。失敗しても画面は閉じず、内容をダイアログで知らせる。</summary>
    public void SafeReload()
    {
        try
        {
            Cursor = Cursors.WaitCursor;
            LoadData();
        }
        catch (Exception ex)
        {
            Ui.ShowError(this, ex);
        }
        finally
        {
            Cursor = Cursors.Default;
        }
    }

    /// <summary>操作を実行して、成功したら一覧を読み直す。</summary>
    protected void Run(Action action, string? successMessage = null)
    {
        try
        {
            Cursor = Cursors.WaitCursor;
            action();
            LoadData();
            if (successMessage is not null) SetStatus(successMessage);
        }
        catch (Exception ex)
        {
            Ui.ShowError(this, ex);
        }
        finally
        {
            Cursor = Cursors.Default;
        }
    }

    /// <summary>編集権限を確かめる。無ければ理由を出して false。</summary>
    protected bool RequireEdit()
    {
        if (CanEdit) return true;
        Ui.Warn(this, "この機能を編集する権限がありません。管理者にお問い合わせください。");
        return false;
    }

    /// <summary>行が選ばれているか確かめる。</summary>
    protected T? RequireSelection<T>() where T : class
    {
        var item = Selected<T>();
        if (item is null) Ui.Warn(this, "対象の行を選んでください。");
        return item;
    }

    /*----------------------------------------------------------------
     * CSV 出力
     *--------------------------------------------------------------*/

    /// <summary>画面に出ている内容をそのまま CSV にする。</summary>
    protected void ExportCsv()
    {
        if (Grid.Rows.Count == 0)
        {
            Ui.Info(this, "出力する行がありません。");
            return;
        }

        try
        {
            var columns = Grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).ToList();
            var rows = Grid.Rows.Cast<DataGridViewRow>()
                .Select(r => columns.Select(c => (object?)r.Cells[c.Index].FormattedValue));

            var path = CsvExporter.BuildPath(App.Settings.ExportFolder, Text);
            CsvExporter.Write(path, columns.Select(c => c.HeaderText), rows);

            App.Audit.Log("EXPORT", FeatureCode, detail: path);
            SetStatus($"CSV を出力しました : {path}");

            if (Ui.Confirm(this, $"CSV を出力しました。\n{path}\n\nフォルダを開きますか?"))
            {
                System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{path}\"");
            }
        }
        catch (Exception ex)
        {
            Ui.ShowError(this, ex);
        }
    }
}
