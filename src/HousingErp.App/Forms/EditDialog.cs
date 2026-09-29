namespace HousingErp.App.Forms;

/// <summary>
/// 入力ダイアログの組み立て役。
///
/// 「ラベル + 入力欄」を上から足していくだけで画面ができる。
/// 業務ごとに専用の Designer ファイルを作らずに済むので、項目の増減が楽になる。
/// </summary>
public sealed class EditDialog : Form
{
    private readonly TableLayoutPanel _table = new()
    {
        Dock = DockStyle.Top,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        ColumnCount = 2,
        Padding = new Padding(14, 12, 14, 6),
    };

    private readonly List<Func<string?>> _validators = new();
    private readonly Panel _scroll = new() { Dock = DockStyle.Fill, AutoScroll = true };

    public EditDialog(string title, int width = 560)
    {
        Text = title;
        Font = Ui.Body;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        BackColor = Color.White;
        ClientSize = new Size(width, 200);

        _table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        _table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Width = 100, Height = 30 };
        var cancel = new Button { Text = "キャンセル", DialogResult = DialogResult.Cancel, Width = 100, Height = 30 };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            FlowDirection = FlowDirection.RightToLeft,
            Height = 46,
            Padding = new Padding(10, 8, 14, 8),
            BackColor = Color.FromArgb(246, 248, 250),
        };
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);

        ok.Click += (_, e) =>
        {
            foreach (var validate in _validators)
            {
                var error = validate();
                if (error is null) continue;
                Ui.Warn(this, error);
                DialogResult = DialogResult.None;
                return;
            }
        };

        _scroll.Controls.Add(_table);
        Controls.Add(_scroll);
        Controls.Add(buttons);

        AcceptButton = ok;
        CancelButton = cancel;
    }

    private int _row;

    private T Add<T>(string label, T control) where T : Control
    {
        var caption = new Label
        {
            Text = label,
            AutoSize = false,
            Height = 26,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0, 4, 6, 4),
            Dock = DockStyle.Fill,
        };

        control.Margin = new Padding(0, 4, 0, 4);
        if (control is not CheckBox && control is not TextBox { Multiline: true }) control.Height = 26;
        control.Dock = DockStyle.Fill;

        _table.Controls.Add(caption, 0, _row);
        _table.Controls.Add(control, 1, _row);
        _row++;

        // 中身が増えるたびに、はみ出さない高さへ調整する
        ClientSize = new Size(ClientSize.Width, Math.Min(760, _table.PreferredSize.Height + 60));
        return control;
    }

    /// <summary>見出し行。項目をまとまりで区切るために使う。</summary>
    public void AddHeading(string text)
    {
        var label = new Label
        {
            Text = text,
            Font = Ui.SubHeading,
            ForeColor = Ui.Accent,
            AutoSize = false,
            Height = 28,
            TextAlign = ContentAlignment.BottomLeft,
            Dock = DockStyle.Fill,
        };
        _table.Controls.Add(label, 0, _row);
        _table.SetColumnSpan(label, 2);
        _row++;
    }

    public TextBox AddText(string label, string? value, int maxLength = 200, bool required = false)
    {
        var box = Add(label, new TextBox { Text = value ?? "", MaxLength = maxLength });
        if (required) Require(label, () => !string.IsNullOrWhiteSpace(box.Text));
        return box;
    }

    public TextBox AddMemo(string label, string? value, int height = 70)
    {
        var box = Add(label, new TextBox
        {
            Text = value ?? "",
            Multiline = true,
            Height = height,
            ScrollBars = ScrollBars.Vertical,
        });
        box.Height = height;
        return box;
    }

    public Label AddReadOnly(string label, string value) =>
        Add(label, new Label
        {
            Text = value,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = Ui.Muted,
        });

    public ComboBox AddCombo(string label, IEnumerable<Ui.Choice> choices, string? selected)
    {
        var combo = Add(label, new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
        combo.Items.AddRange(choices.Cast<object>().ToArray());
        combo.SelectedItem = combo.Items.Cast<Ui.Choice>().FirstOrDefault(c => c.Value == (selected ?? ""))
                             ?? (combo.Items.Count > 0 ? combo.Items[0] : null);
        return combo;
    }

    /// <summary>マスタから選ぶコンボ。value は ID、表示は ToString()。</summary>
    public ComboBox AddPicker<T>(string label, IEnumerable<T> items, Func<T, int> id, int? selected,
                                 bool allowEmpty = true) where T : class
    {
        var combo = Add(label, new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList });
        var list = new List<object>();
        if (allowEmpty) list.Add(new Ui.Choice("", "(未選択)"));
        list.AddRange(items.Cast<object>());
        combo.Items.AddRange(list.ToArray());

        var match = selected.HasValue
            ? list.OfType<T>().FirstOrDefault(x => id(x) == selected.Value)
            : null;
        combo.SelectedItem = (object?)match ?? (combo.Items.Count > 0 ? combo.Items[0] : null);
        return combo;
    }

    public DateTimePicker AddDate(string label, DateTime? value, bool allowEmpty = false)
    {
        var picker = Add(label, new DateTimePicker
        {
            Format = DateTimePickerFormat.Short,
            ShowCheckBox = allowEmpty,
            Checked = !allowEmpty || value.HasValue,
            Value = value ?? DateTime.Today,
        });
        return picker;
    }

    public NumericUpDown AddNumber(string label, decimal value, int decimals = 0,
                                   decimal max = 999_999_999_999m, decimal min = 0m)
    {
        var box = Add(label, new NumericUpDown
        {
            DecimalPlaces = decimals,
            Maximum = max,
            Minimum = min,
            ThousandsSeparator = true,
            Value = Math.Clamp(value, min, max),
            TextAlign = HorizontalAlignment.Right,
        });
        return box;
    }

    public CheckBox AddCheck(string label, bool value, string? text = null)
    {
        var check = Add(label, new CheckBox { Checked = value, Text = text ?? "", AutoSize = false, Height = 24 });
        return check;
    }

    /// <summary>入力チェックを足す。OK を押したときに走る。</summary>
    public void Require(string label, Func<bool> isValid) =>
        _validators.Add(() => isValid() ? null : $"「{label}」を入力してください。");

    public void Validate(Func<string?> validator) => _validators.Add(validator);

    /// <summary>ダイアログを出して、OK が押されたかどうかを返す。</summary>
    public bool Ask(IWin32Window owner) => ShowDialog(owner) == DialogResult.OK;

    /*----------------------------------------------------------------
     * 入力値の取り出し
     *--------------------------------------------------------------*/

    public static string? TextOf(TextBox box) => string.IsNullOrWhiteSpace(box.Text) ? null : box.Text.Trim();

    public static string CodeOf(ComboBox combo) => combo.SelectedItem is Ui.Choice c ? c.Value : "";

    public static DateTime? DateOf(DateTimePicker picker) => picker.Checked ? picker.Value.Date : null;

    public static int? IdOf<T>(ComboBox combo, Func<T, int> id) where T : class =>
        combo.SelectedItem is T item ? id(item) : null;

    public static T? ItemOf<T>(ComboBox combo) where T : class => combo.SelectedItem as T;
}
