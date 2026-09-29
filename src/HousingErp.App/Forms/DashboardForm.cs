namespace HousingErp.App.Forms;

/// <summary>
/// ダッシュボード。
/// 5 事業の指標と「今日やること」を 1 画面にまとめ、そこから各業務画面へ飛べるようにする。
/// </summary>
public sealed class DashboardForm : Form
{
    private readonly AppServices _app = AppServices.Current;

    private readonly FlowLayoutPanel _kpis = new()
    {
        Dock = DockStyle.Fill,
        AutoScroll = true,
        Padding = new Padding(8),
        BackColor = Color.White,
    };

    private readonly SplitContainer _split = new() { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
    private readonly DataGridView _segments = NewGrid();
    private readonly DataGridView _todos = NewGrid();
    private readonly Label _header = new()
    {
        Dock = DockStyle.Top,
        Height = 44,
        Font = Ui.Heading,
        ForeColor = Ui.Accent,
        Padding = new Padding(12, 8, 0, 0),
    };

    public DashboardForm()
    {
        Text = "ダッシュボード";
        FormBorderStyle = FormBorderStyle.None;
        Dock = DockStyle.Fill;
        BackColor = Color.White;
        Font = Ui.Body;

        var user = _app.Auth.CurrentUser;
        _header.Text = $"ようこそ {user?.UserName} さん　({DateTime.Today:yyyy年M月d日})";

        var toolbar = new ToolStrip { Dock = DockStyle.Top, GripStyle = ToolStripGripStyle.Hidden, RenderMode = ToolStripRenderMode.System };
        var reload = new ToolStripButton("再読み込み") { DisplayStyle = ToolStripItemDisplayStyle.Text };
        reload.Click += (_, _) => Reload();
        toolbar.Items.Add(reload);

        // ダブルクリックが使いにくい場面 (キーボード操作など) のために、ボタンからも開けるようにする
        var open = new ToolStripButton("選択した行を開く") { DisplayStyle = ToolStripItemDisplayStyle.Text };
        open.Click += (_, _) => OpenSelectedTodo();
        toolbar.Items.Add(open);

        var bottom = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
        };

        bottom.Panel1.Controls.Add(_segments);
        bottom.Panel1.Controls.Add(Caption("セグメント別 売上・原価の累計 (請求ベース)"));
        bottom.Panel2.Controls.Add(_todos);
        bottom.Panel2.Controls.Add(Caption("今日やること (期日順。ダブルクリックで該当画面へ)"));

        _split.Panel1.Controls.Add(_kpis);
        _split.Panel2.Controls.Add(bottom);

        Controls.Add(_split);
        Controls.Add(toolbar);
        Controls.Add(_header);

        BuildSegmentColumns();
        BuildTodoColumns();

        _todos.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0) return;
            _todos.CurrentCell = _todos.Rows[e.RowIndex].Cells[0];
            OpenSelectedTodo();
        };

        // 分割位置は、画面の大きさが決まってから入れる (最大化で開くため)
        Load += (_, _) =>
        {
            bottom.SplitterDistance = Math.Max(400, bottom.Width * 55 / 100);
            Reload();
        };

        // 幅が変わるとカードの並びも変わるので、高さを取り直す
        Resize += (_, _) => AdjustKpiHeight();
    }

    /// <summary>
    /// 「今日やること」から業務画面へ移りたいときに発生する。引数は機能コード。
    ///
    /// この画面は主画面の中に埋め込んで表示するため、自分から主画面を探しに行くと
    /// 自分自身を拾ってしまう。移動の指示はイベントで外へ出し、主画面側で受ける。
    /// </summary>
    public event EventHandler<string>? NavigateRequested;

    /// <summary>「やること」の行が選ばれているか。</summary>
    public bool HasSelectedTodo => _todos.CurrentRow?.DataBoundItem is TodoItem;

    /// <summary>選択している「やること」に対応する業務画面を開く。</summary>
    public void OpenSelectedTodo()
    {
        if (_todos.CurrentRow?.DataBoundItem is not TodoItem todo)
        {
            Ui.Info(this, "開きたい行を選んでください。");
            return;
        }

        NavigateRequested?.Invoke(this, todo.FeatureCode);
    }

    private static DataGridView NewGrid() => new()
    {
        Dock = DockStyle.Fill,
        AllowUserToAddRows = false,
        ReadOnly = true,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        MultiSelect = false,
        AutoGenerateColumns = false,
        RowHeadersVisible = false,
        BorderStyle = BorderStyle.None,
        BackgroundColor = Color.White,
        EnableHeadersVisualStyles = false,
    };

    private static Label Caption(string text) => new()
    {
        Text = text,
        Dock = DockStyle.Top,
        Height = 26,
        Font = Ui.SubHeading,
        ForeColor = Color.White,
        BackColor = Ui.Accent,
        TextAlign = ContentAlignment.MiddleLeft,
        Padding = new Padding(8, 0, 0, 0),
    };

    private void BuildSegmentColumns()
    {
        void Add(string header, string prop, int width, bool money = false)
        {
            var column = new DataGridViewTextBoxColumn
            {
                HeaderText = header, DataPropertyName = prop, Width = width,
            };
            if (money)
            {
                column.DefaultCellStyle.Format = "#,##0";
                column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            }
            _segments.Columns.Add(column);
        }

        _segments.ColumnHeadersDefaultCellStyle.BackColor = Ui.AccentLight;
        _segments.ColumnHeadersDefaultCellStyle.Font = Ui.SubHeading;
        _segments.AlternatingRowsDefaultCellStyle.BackColor = Ui.GridAlt;

        Add("事業", nameof(SegmentPl.SegmentName), 170);
        Add("売上 (税抜)", nameof(SegmentPl.SalesAmount), 120, money: true);
        Add("原価", nameof(SegmentPl.CostAmount), 120, money: true);
        Add("差引", nameof(SegmentPl.GrossProfit), 120, money: true);
        Add("請求件数", nameof(SegmentPl.InvoiceCount), 80, money: true);
        Add("未入金", nameof(SegmentPl.UnpaidAmount), 120, money: true);
    }

    private void BuildTodoColumns()
    {
        void Add(string header, string prop, int width, string? format = null)
        {
            var column = new DataGridViewTextBoxColumn
            {
                HeaderText = header, DataPropertyName = prop, Width = width,
            };
            if (format is not null) column.DefaultCellStyle.Format = format;
            _todos.Columns.Add(column);
        }

        _todos.ColumnHeadersDefaultCellStyle.BackColor = Ui.AccentLight;
        _todos.ColumnHeadersDefaultCellStyle.Font = Ui.SubHeading;
        _todos.AlternatingRowsDefaultCellStyle.BackColor = Ui.GridAlt;

        Add("期日", nameof(TodoItem.DueDate), 90, "yyyy/MM/dd");
        Add("区分", nameof(TodoItem.Category), 110);
        Add("件名", nameof(TodoItem.Title), 260);
        Add("内容", nameof(TodoItem.Detail), 420);
    }

    private void Reload()
    {
        try
        {
            Cursor = Cursors.WaitCursor;

            _kpis.Controls.Clear();
            foreach (var kpi in _app.Dashboard.GetKpis())
            {
                _kpis.Controls.Add(BuildCard(kpi));
            }

            _segments.DataSource = _app.Dashboard.GetSegmentPl();

            var user = _app.Auth.CurrentUser;
            var todos = _app.Dashboard.GetTodos(user?.UserId ?? 0, user?.RoleCode ?? "STAFF");
            _todos.DataSource = todos;

            foreach (DataGridViewRow row in _todos.Rows)
            {
                if (row.DataBoundItem is TodoItem todo && todo.IsOverdue)
                {
                    row.DefaultCellStyle.BackColor = Ui.AlertBack;
                    row.DefaultCellStyle.ForeColor = Ui.Alert;
                }
            }

            AdjustKpiHeight();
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

    /// <summary>
    /// 指標カードが収まる高さに上段を合わせる。
    /// カードは横に並べて折り返すため、ウィンドウ幅によって段数が変わる。
    /// </summary>
    private void AdjustKpiHeight()
    {
        if (_kpis.Controls.Count == 0 || _split.Height <= 0) return;

        var card = _kpis.Controls[0];
        var cardWidth = card.Width + card.Margin.Horizontal;
        var cardHeight = card.Height + card.Margin.Vertical;
        if (cardWidth <= 0 || cardHeight <= 0) return;

        var columns = Math.Max(1, (_kpis.ClientSize.Width - _kpis.Padding.Horizontal) / cardWidth);
        var rows = (int)Math.Ceiling(_kpis.Controls.Count / (double)columns);
        var needed = rows * cardHeight + _kpis.Padding.Vertical + 4;

        // 下段 (一覧) を潰さない範囲に収める
        var max = Math.Max(140, _split.Height - 240);
        _split.SplitterDistance = Math.Clamp(needed, 140, max);
    }

    /// <summary>指標 1 件分のカード。注意が必要なものは赤くする。</summary>
    private static Panel BuildCard(KpiItem kpi)
    {
        var card = new Panel
        {
            Width = 236,
            Height = 92,
            Margin = new Padding(6),
            BackColor = kpi.IsAlert ? Ui.AlertBack : Color.White,
            BorderStyle = BorderStyle.FixedSingle,
        };

        card.Controls.Add(new Label
        {
            Text = kpi.Category,
            ForeColor = Ui.Muted,
            Bounds = new Rectangle(10, 6, 216, 16),
        });
        card.Controls.Add(new Label
        {
            Text = kpi.Title,
            Font = Ui.SubHeading,
            ForeColor = kpi.IsAlert ? Ui.Alert : Ui.Accent,
            Bounds = new Rectangle(10, 22, 216, 18),
        });
        card.Controls.Add(new Label
        {
            Text = kpi.Value,
            Font = Ui.Big,
            ForeColor = kpi.IsAlert ? Ui.Alert : Color.Black,
            Bounds = new Rectangle(10, 40, 216, 28),
            AutoEllipsis = true,
        });
        card.Controls.Add(new Label
        {
            Text = kpi.Note,
            ForeColor = Ui.Muted,
            Bounds = new Rectangle(10, 70, 216, 16),
            AutoEllipsis = true,
        });

        return card;
    }
}
