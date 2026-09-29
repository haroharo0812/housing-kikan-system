namespace HousingErp.App.Forms;

/*====================================================================
 * マスタ管理の画面
 *==================================================================*/

/// <summary>取引先マスタ。顧客・仕入先・テナント・オーナーなどを 1 つの台帳で持つ。</summary>
public sealed class PartnerForm : ListFormBase
{
    private readonly ComboBox _type;
    private readonly TextBox _keyword;
    private readonly CheckBox _activeOnly;

    public PartnerForm() : base("M_PARTNER", "取引先マスタ")
    {
        AddButton("新規", (_, _) => OnNew(), requireEdit: true);
        AddButton("編集", (_, _) => OnEditSelected(), requireEdit: true);
        AddStandardButtons();

        _type = AddFilterCombo("種別", Ui.Choices(Codes.PartnerTypes), 130);
        _keyword = AddFilterText("名称・コード");
        _activeOnly = AddFilterCheck("有効のみ", true);

        AddColumn("コード", nameof(Partner.PartnerCode), 80);
        AddColumn("名称", nameof(Partner.PartnerName), 240);
        AddColumn("フリガナ", nameof(Partner.PartnerKana), 200);
        AddColumn("種別", nameof(Partner.PartnerTypeName), 90);
        AddColumn("電話", nameof(Partner.Tel), 120);
        AddColumn("所在地", nameof(Partner.Address), 260);
        AddColumn("担当者", nameof(Partner.ContactName), 120);
        AddColumn("登録番号", nameof(Partner.InvoiceRegNo), 140);
        AddColumn("締日", nameof(Partner.ClosingDay), 55, alignRight: true);
        AddColumn("支払月", nameof(Partner.PaymentMonths), 65, alignRight: true);
        AddColumn("支払日", nameof(Partner.PaymentDay), 65, alignRight: true);
        AddColumn("有効", nameof(Partner.IsActive), 55);
    }

    protected override void LoadData() =>
        Bind(App.Master.GetPartners(Value(_type), Value(_keyword), _activeOnly.Checked));

    protected override void OnNew() => Edit(new Partner { PartnerType = "CUSTOMER", IsActive = true });

    protected override void OnEditSelected()
    {
        var partner = RequireSelection<Partner>();
        if (partner is not null) Edit(partner);
    }

    private void Edit(Partner p)
    {
        if (!RequireEdit()) return;

        var dialog = new EditDialog(p.PartnerId == 0 ? "取引先の登録" : $"取引先の編集 ({p.PartnerCode})", 580);
        var type = dialog.AddCombo("種別", Ui.Choices(Codes.PartnerTypes, null), p.PartnerType);
        var code = dialog.AddText("コード (空欄で自動採番)", p.PartnerCode, 12);
        var name = dialog.AddText("名称", p.PartnerName, 100, required: true);
        var kana = dialog.AddText("フリガナ", p.PartnerKana, 100);
        var individual = dialog.AddCheck("区分", p.IsIndividual, "個人");
        var zip = dialog.AddText("郵便番号", p.PostalCode, 8);
        var address = dialog.AddText("所在地", p.Address);
        var tel = dialog.AddText("電話番号", p.Tel, 20);
        var email = dialog.AddText("メールアドレス", p.Email, 120);
        var contact = dialog.AddText("担当者", p.ContactName, 60);
        var reg = dialog.AddText("適格請求書登録番号", p.InvoiceRegNo, 20);
        dialog.AddHeading("支払条件");
        var closing = dialog.AddNumber("締日 (31=月末)", p.ClosingDay, 0, 31, 1);
        var months = dialog.AddNumber("支払月数", p.PaymentMonths, 0, 6);
        var payday = dialog.AddNumber("支払日 (31=月末)", p.PaymentDay, 0, 31, 1);
        dialog.AddHeading("振込先");
        var bank = dialog.AddText("金融機関", p.BankName, 60);
        var branch = dialog.AddText("支店", p.BranchName, 60);
        var account = dialog.AddText("口座番号", p.AccountNumber, 20);
        var holder = dialog.AddText("口座名義", p.AccountHolder, 100);
        var active = dialog.AddCheck("有効", p.IsActive, "この取引先を使用する");
        var remarks = dialog.AddMemo("備考", p.Remarks, 60);

        if (!dialog.Ask(this)) return;

        p.PartnerType = EditDialog.CodeOf(type);
        p.PartnerCode = code.Text.Trim();
        p.PartnerName = name.Text.Trim();
        p.PartnerKana = EditDialog.TextOf(kana);
        p.IsIndividual = individual.Checked;
        p.PostalCode = EditDialog.TextOf(zip);
        p.Address = EditDialog.TextOf(address);
        p.Tel = EditDialog.TextOf(tel);
        p.Email = EditDialog.TextOf(email);
        p.ContactName = EditDialog.TextOf(contact);
        p.InvoiceRegNo = EditDialog.TextOf(reg);
        p.ClosingDay = (byte)closing.Value;
        p.PaymentMonths = (byte)months.Value;
        p.PaymentDay = (byte)payday.Value;
        p.BankName = EditDialog.TextOf(bank);
        p.BranchName = EditDialog.TextOf(branch);
        p.AccountNumber = EditDialog.TextOf(account);
        p.AccountHolder = EditDialog.TextOf(holder);
        p.IsActive = active.Checked;
        p.Remarks = EditDialog.TextOf(remarks);

        Run(() =>
        {
            var id = App.Master.SavePartner(p);
            App.Audit.Log(p.PartnerId == 0 ? "CREATE" : "UPDATE", FeatureCode, "PARTNER", id, p.PartnerName);
        }, "取引先を保存しました。");
    }
}

/// <summary>商品マスタ。住宅商品・賃料科目・介護サービス・メンテナンス品目。</summary>
public sealed class ItemForm : ListFormBase
{
    private readonly ComboBox _category;
    private readonly ComboBox _segment;

    public ItemForm() : base("M_ITEM", "商品マスタ")
    {
        AddButton("新規", (_, _) => OnNew(), requireEdit: true);
        AddButton("編集", (_, _) => OnEditSelected(), requireEdit: true);
        AddStandardButtons();

        _category = AddFilterCombo("分類", Ui.Choices(Codes.ItemCategories), 150);
        _segment = AddFilterCombo("事業", Ui.Choices(
            App.Master.GetSegments().ToDictionary(s => s.SegmentCode, s => s.ShortName)), 130);

        AddColumn("コード", nameof(Item.ItemCode), 120);
        AddColumn("名称", nameof(Item.ItemName), 300);
        AddColumn("分類", nameof(Item.ItemCategory), 110);
        AddColumn("事業", nameof(Item.SegmentCode), 60);
        AddColumn("単位", nameof(Item.UnitName), 60);
        AddMoneyColumn("標準単価", nameof(Item.UnitPrice), 130);
        AddColumn("有効", nameof(Item.IsActive), 55);
    }

    protected override void LoadData() =>
        Bind(App.Master.GetItems(Value(_category), Value(_segment), activeOnly: false));

    protected override void OnNew() => Edit(new Item { ItemCategory = "OPTION", IsActive = true });

    protected override void OnEditSelected()
    {
        var item = RequireSelection<Item>();
        if (item is not null) Edit(item);
    }

    private void Edit(Item item)
    {
        if (!RequireEdit()) return;

        var dialog = new EditDialog(item.ItemId == 0 ? "商品の登録" : $"商品の編集 ({item.ItemCode})", 560);
        var code = dialog.AddText("コード", item.ItemCode, 16, required: true);
        var name = dialog.AddText("名称", item.ItemName, 100, required: true);
        var category = dialog.AddCombo("分類", Ui.Choices(Codes.ItemCategories, null), item.ItemCategory);
        var segment = dialog.AddCombo("事業", Ui.Choices(
            App.Master.GetSegments().ToDictionary(s => s.SegmentCode, s => s.SegmentName)), item.SegmentCode);
        var unit = dialog.AddText("単位", item.UnitName, 10);
        var price = dialog.AddNumber("標準単価", item.UnitPrice);
        var tax = dialog.AddPicker("税区分", App.Master.GetTaxClasses(), t => t.TaxClassId, item.TaxClassId);
        var account = dialog.AddPicker("売上科目", App.Master.GetAccounts(), a => a.AccountId, item.AccountId);
        var active = dialog.AddCheck("有効", item.IsActive, "この商品を使用する");

        if (!dialog.Ask(this)) return;

        item.ItemCode = code.Text.Trim();
        item.ItemName = name.Text.Trim();
        item.ItemCategory = EditDialog.CodeOf(category);
        item.SegmentCode = string.IsNullOrEmpty(EditDialog.CodeOf(segment)) ? null : EditDialog.CodeOf(segment);
        item.UnitName = EditDialog.TextOf(unit);
        item.UnitPrice = price.Value;
        item.TaxClassId = EditDialog.IdOf<TaxClass>(tax, t => t.TaxClassId);
        item.AccountId = EditDialog.IdOf<Account>(account, a => a.AccountId);
        item.IsActive = active.Checked;

        Run(() =>
        {
            var id = App.Master.SaveItem(item);
            App.Audit.Log(item.ItemId == 0 ? "CREATE" : "UPDATE", FeatureCode, "ITEM", id, item.ItemName);
        }, "商品を保存しました。");
    }
}

/// <summary>利用者マスタ。ロールと決裁限度額を設定する。</summary>
public sealed class UserForm : ListFormBase
{
    public UserForm() : base("M_USER", "利用者マスタ")
    {
        AddButton("新規", (_, _) => OnNew(), requireEdit: true);
        AddButton("編集", (_, _) => OnEditSelected(), requireEdit: true);
        AddButton("パスワード初期化", (_, _) => ResetPassword(), requireEdit: true);
        AddStandardButtons();

        AddColumn("ログインID", nameof(User.LoginId), 130);
        AddColumn("氏名", nameof(User.UserName), 160);
        AddColumn("フリガナ", nameof(User.UserKana), 160);
        AddColumn("部門", nameof(User.DepartmentName), 200);
        AddColumn("権限", nameof(User.RoleName), 100);
        AddMoneyColumn("決裁限度額", nameof(User.ApprovalLimit), 150);
        AddColumn("メール", nameof(User.Email), 220);
        AddColumn("有効", nameof(User.IsActive), 55);
        AddColumn("最終ログイン", nameof(User.LastLoginAt), 140, "yyyy/MM/dd HH:mm");
    }

    protected override void LoadData() => Bind(App.Master.GetUsers());

    protected override void OnNew() => Edit(new User { RoleCode = "STAFF", IsActive = true });

    protected override void OnEditSelected()
    {
        var user = RequireSelection<User>();
        if (user is not null) Edit(user);
    }

    private void Edit(User u)
    {
        if (!RequireEdit()) return;

        var isNew = u.UserId == 0;
        var dialog = new EditDialog(isNew ? "利用者の登録" : $"利用者の編集 ({u.LoginId})", 540);
        var loginId = dialog.AddText("ログインID", u.LoginId, 30, required: true);
        var name = dialog.AddText("氏名", u.UserName, 60, required: true);
        var kana = dialog.AddText("フリガナ", u.UserKana, 60);
        var dept = dialog.AddPicker("部門", App.Master.GetDepartments(), d => d.DepartmentId, u.DepartmentId);
        var role = dialog.AddCombo("権限", Ui.Choices(Codes.Roles, null), u.RoleCode);
        var limit = dialog.AddNumber("決裁限度額", u.ApprovalLimit);
        var email = dialog.AddText("メールアドレス", u.Email, 120);
        var active = dialog.AddCheck("有効", u.IsActive, "ログインを許可する");
        var password = isNew ? dialog.AddText("初期パスワード", "", 128) : null;

        if (isNew && password is not null)
        {
            password.UseSystemPasswordChar = true;
            dialog.Validate(() => PasswordHasher.ValidateStrength(password.Text));
        }

        if (!dialog.Ask(this)) return;

        u.LoginId = loginId.Text.Trim();
        u.UserName = name.Text.Trim();
        u.UserKana = EditDialog.TextOf(kana);
        u.DepartmentId = EditDialog.IdOf<Department>(dept, d => d.DepartmentId);
        u.RoleCode = EditDialog.CodeOf(role);
        u.ApprovalLimit = limit.Value;
        u.Email = EditDialog.TextOf(email);
        u.IsActive = active.Checked;

        Run(() =>
        {
            var id = App.Master.SaveUser(u, password?.Text);
            App.Audit.Log(isNew ? "CREATE" : "UPDATE", FeatureCode, "USER", id, u.LoginId);
        }, "利用者を保存しました。");
    }

    private void ResetPassword()
    {
        var user = RequireSelection<User>();
        if (user is null || !RequireEdit()) return;

        var dialog = new EditDialog($"パスワードの初期化 ({user.LoginId})", 480);
        dialog.AddReadOnly("対象", $"{user.UserName} ({user.LoginId})");
        var password = dialog.AddText("新しいパスワード", "", 128);
        password.UseSystemPasswordChar = true;
        dialog.Validate(() => PasswordHasher.ValidateStrength(password.Text));

        if (!dialog.Ask(this)) return;

        Run(() =>
        {
            var (ok, error) = App.Auth.ResetPassword(user.UserId, password.Text);
            if (!ok) throw new InvalidOperationException(error ?? "初期化できませんでした。");
            App.Audit.Log("RESET_PASSWORD", FeatureCode, "USER", user.UserId, user.LoginId);
        }, "パスワードを初期化しました。本人に伝えて変更を促してください。");
    }
}

/// <summary>部門マスタ。</summary>
public sealed class DepartmentForm : ListFormBase
{
    public DepartmentForm() : base("M_DEPARTMENT", "部門マスタ")
    {
        AddButton("新規", (_, _) => OnNew(), requireEdit: true);
        AddButton("編集", (_, _) => OnEditSelected(), requireEdit: true);
        AddStandardButtons();

        AddColumn("コード", nameof(Department.DepartmentCode), 90);
        AddColumn("部門名", nameof(Department.DepartmentName), 260);
        AddColumn("事業", nameof(Department.SegmentCode), 70);
        AddColumn("並び順", nameof(Department.SortOrder), 70, alignRight: true);
        AddColumn("有効", nameof(Department.IsActive), 55);
    }

    protected override void LoadData() => Bind(App.Master.GetDepartments(activeOnly: false));

    protected override void OnNew() => Edit(new Department { IsActive = true });

    protected override void OnEditSelected()
    {
        var dept = RequireSelection<Department>();
        if (dept is not null) Edit(dept);
    }

    private void Edit(Department d)
    {
        if (!RequireEdit()) return;

        var dialog = new EditDialog(d.DepartmentId == 0 ? "部門の登録" : $"部門の編集 ({d.DepartmentCode})", 500);
        var code = dialog.AddText("コード", d.DepartmentCode, 10, required: true);
        var name = dialog.AddText("部門名", d.DepartmentName, 60, required: true);
        var segment = dialog.AddCombo("事業", Ui.Choices(
            App.Master.GetSegments().ToDictionary(s => s.SegmentCode, s => s.SegmentName)), d.SegmentCode);
        var sort = dialog.AddNumber("並び順", d.SortOrder, 0, 9999);
        var active = dialog.AddCheck("有効", d.IsActive, "この部門を使用する");

        if (!dialog.Ask(this)) return;

        d.DepartmentCode = code.Text.Trim();
        d.DepartmentName = name.Text.Trim();
        d.SegmentCode = string.IsNullOrEmpty(EditDialog.CodeOf(segment)) ? null : EditDialog.CodeOf(segment);
        d.SortOrder = (int)sort.Value;
        d.IsActive = active.Checked;

        Run(() =>
        {
            var id = App.Master.SaveDepartment(d);
            App.Audit.Log(d.DepartmentId == 0 ? "CREATE" : "UPDATE", FeatureCode, "DEPARTMENT", id, d.DepartmentName);
        }, "部門を保存しました。");
    }
}

/// <summary>勘定科目と税区分の確認。</summary>
public sealed class AccountForm : ListFormBase
{
    private readonly ComboBox _view;

    public AccountForm() : base("M_ACCOUNT", "勘定科目マスタ")
    {
        AddStandardButtons();

        _view = AddFilterCombo("表示", new List<Ui.Choice>
        {
            new("ACCOUNT", "勘定科目"),
            new("TAX", "税区分"),
        }, 140);

        BuildAccountColumns();
    }

    private void BuildAccountColumns()
    {
        Grid.Columns.Clear();
        AddColumn("コード", nameof(Account.AccountCode), 90);
        AddColumn("科目名", nameof(Account.AccountName), 260);
        AddColumn("区分", nameof(Account.AccountType), 110);
        AddColumn("貸借", nameof(Account.DebitCredit), 60);
        AddColumn("有効", nameof(Account.IsActive), 55);
    }

    private void BuildTaxColumns()
    {
        Grid.Columns.Clear();
        AddColumn("コード", nameof(TaxClass.TaxClassCode), 90);
        AddColumn("名称", nameof(TaxClass.TaxClassName), 260);
        AddColumn("税率", nameof(TaxClass.TaxRate), 90, "0.0%", alignRight: true);
        AddColumn("軽減税率", nameof(TaxClass.IsReduced), 90);
        AddColumn("非課税", nameof(TaxClass.IsNonTaxable), 80);
    }

    protected override void LoadData()
    {
        if (Value(_view) == "TAX")
        {
            BuildTaxColumns();
            Bind(App.Master.GetTaxClasses());
            return;
        }

        BuildAccountColumns();
        Bind(App.Master.GetAccounts(activeOnly: false));
    }
}

/// <summary>監査ログ。誰が何をしたかを追う。</summary>
public sealed class AuditForm : ListFormBase
{
    private readonly DateTimePicker _from;
    private readonly DateTimePicker _to;
    private readonly TextBox _loginId;
    private readonly TextBox _action;

    public AuditForm() : base("AUDIT", "監査ログ")
    {
        AddStandardButtons();

        _from = AddFilterDate("期間", DateTime.Today.AddDays(-7));
        _to = AddFilterDate("〜", DateTime.Today);
        _loginId = AddFilterText("ログインID", 130);
        _action = AddFilterText("操作", 120);

        AddColumn("日時", nameof(AuditLog.LoggedAt), 150, "yyyy/MM/dd HH:mm:ss");
        AddColumn("ログインID", nameof(AuditLog.LoginId), 120);
        AddColumn("機能", nameof(AuditLog.FeatureCode), 140);
        AddColumn("操作", nameof(AuditLog.Action), 120);
        AddColumn("対象", nameof(AuditLog.TargetType), 120);
        AddColumn("対象ID", nameof(AuditLog.TargetId), 80, alignRight: true);
        AddColumn("内容", nameof(AuditLog.Detail), 460);
    }

    protected override void LoadData() =>
        Bind(App.Audit.Search(Value(_from), Value(_to), Value(_loginId), Value(_action)));
}
