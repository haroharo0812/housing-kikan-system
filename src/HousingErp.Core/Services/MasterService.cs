using Microsoft.Data.SqlClient;
using HousingErp.Core.Data;
using HousingErp.Core.Models;

namespace HousingErp.Core.Services;

/// <summary>取引先・商品・勘定科目・部門・利用者といった、事業をまたいで使うマスタ。</summary>
public sealed class MasterService
{
    private readonly Database _db;

    public MasterService(Database db) => _db = db;

    /*================ 自社情報 ================*/

    public SystemConfig? GetSystemConfig() => _db.QueryFirst(
        "SELECT TOP (1) * FROM dbo.m_system_config ORDER BY ConfigId",
        r => new SystemConfig
        {
            ConfigId = r.GetInt("ConfigId"),
            CompanyName = r.GetStr("CompanyName"),
            CompanyKana = r.GetStrOrNull("CompanyKana"),
            PostalCode = r.GetStrOrNull("PostalCode"),
            Address = r.GetStrOrNull("Address"),
            Tel = r.GetStrOrNull("Tel"),
            InvoiceRegNo = r.GetStrOrNull("InvoiceRegNo"),
            FiscalStartMonth = (byte)r.GetInt("FiscalStartMonth"),
        });

    /*================ 事業セグメント ================*/

    public List<Segment> GetSegments(bool activeOnly = true) => _db.Query(
        $"SELECT * FROM dbo.m_segment {(activeOnly ? "WHERE IsActive = 1" : "")} ORDER BY SortOrder",
        r => new Segment
        {
            SegmentCode = r.GetStr("SegmentCode"),
            SegmentName = r.GetStr("SegmentName"),
            ShortName = r.GetStr("ShortName"),
            SortOrder = r.GetInt("SortOrder"),
            IsActive = r.GetBool("IsActive"),
        });

    /*================ 部門 ================*/

    public List<Department> GetDepartments(bool activeOnly = true) => _db.Query(
        $"SELECT * FROM dbo.m_department {(activeOnly ? "WHERE IsActive = 1" : "")} ORDER BY SortOrder, DepartmentCode",
        r => new Department
        {
            DepartmentId = r.GetInt("DepartmentId"),
            DepartmentCode = r.GetStr("DepartmentCode"),
            DepartmentName = r.GetStr("DepartmentName"),
            SegmentCode = r.GetStrOrNull("SegmentCode"),
            ParentId = r.GetIntOrNull("ParentId"),
            SortOrder = r.GetInt("SortOrder"),
            IsActive = r.GetBool("IsActive"),
        });

    public int SaveDepartment(Department d)
    {
        if (d.DepartmentId == 0)
        {
            return _db.InTransaction((con, tx) => Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.m_department (DepartmentCode, DepartmentName, SegmentCode, ParentId, SortOrder, IsActive)
                VALUES (@code, @name, @seg, @parent, @sort, @active);
                SELECT SCOPE_IDENTITY();
                """,
                ("@code", d.DepartmentCode), ("@name", d.DepartmentName), ("@seg", d.SegmentCode),
                ("@parent", d.ParentId), ("@sort", d.SortOrder), ("@active", d.IsActive)));
        }

        _db.Execute(
            """
            UPDATE dbo.m_department
            SET DepartmentCode = @code, DepartmentName = @name, SegmentCode = @seg,
                ParentId = @parent, SortOrder = @sort, IsActive = @active
            WHERE DepartmentId = @id
            """,
            ("@code", d.DepartmentCode), ("@name", d.DepartmentName), ("@seg", d.SegmentCode),
            ("@parent", d.ParentId), ("@sort", d.SortOrder), ("@active", d.IsActive), ("@id", d.DepartmentId));
        return d.DepartmentId;
    }

    /*================ 利用者 ================*/

    public List<User> GetUsers(bool activeOnly = false) => _db.Query(
        $"""
        SELECT u.*, ISNULL(d.DepartmentName, N'') AS DepartmentName
        FROM dbo.m_user u
        LEFT JOIN dbo.m_department d ON d.DepartmentId = u.DepartmentId
        {(activeOnly ? "WHERE u.IsActive = 1" : "")}
        ORDER BY u.LoginId
        """,
        AuthService.MapUser);

    public User? GetUser(int userId) => _db.QueryFirst(
        """
        SELECT u.*, ISNULL(d.DepartmentName, N'') AS DepartmentName
        FROM dbo.m_user u
        LEFT JOIN dbo.m_department d ON d.DepartmentId = u.DepartmentId
        WHERE u.UserId = @id
        """,
        AuthService.MapUser, ("@id", userId));

    /// <summary>利用者の登録・更新。新規登録のときだけ初期パスワードを設定する。</summary>
    public int SaveUser(User u, string? initialPassword = null)
    {
        if (u.UserId == 0)
        {
            if (string.IsNullOrEmpty(initialPassword))
                throw new ArgumentException("新規登録には初期パスワードが必要です。", nameof(initialPassword));

            return _db.InTransaction((con, tx) => Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.m_user
                    (LoginId, UserName, UserKana, PasswordHash, DepartmentId, RoleCode, Email, ApprovalLimit, IsActive)
                VALUES
                    (@loginId, @name, @kana, @hash, @dept, @role, @email, @limit, @active);
                SELECT SCOPE_IDENTITY();
                """,
                ("@loginId", u.LoginId), ("@name", u.UserName), ("@kana", u.UserKana),
                ("@hash", PasswordHasher.Create(initialPassword)), ("@dept", u.DepartmentId),
                ("@role", u.RoleCode), ("@email", u.Email), ("@limit", u.ApprovalLimit), ("@active", u.IsActive)));
        }

        _db.Execute(
            """
            UPDATE dbo.m_user
            SET LoginId = @loginId, UserName = @name, UserKana = @kana, DepartmentId = @dept,
                RoleCode = @role, Email = @email, ApprovalLimit = @limit, IsActive = @active
            WHERE UserId = @id
            """,
            ("@loginId", u.LoginId), ("@name", u.UserName), ("@kana", u.UserKana),
            ("@dept", u.DepartmentId), ("@role", u.RoleCode), ("@email", u.Email),
            ("@limit", u.ApprovalLimit), ("@active", u.IsActive), ("@id", u.UserId));
        return u.UserId;
    }

    /*================ 取引先 ================*/

    public List<Partner> GetPartners(string? partnerType = null, string? keyword = null, bool activeOnly = true)
        => _db.Query(
            """
            SELECT *
            FROM dbo.m_partner
            WHERE (@type IS NULL OR PartnerType = @type)
              AND (@active = 0 OR IsActive = 1)
              AND (@kw IS NULL OR PartnerName LIKE @kw OR PartnerKana LIKE @kw OR PartnerCode LIKE @kw)
            ORDER BY PartnerCode
            """,
            MapPartner,
            ("@type", string.IsNullOrWhiteSpace(partnerType) ? null : partnerType),
            ("@active", activeOnly),
            ("@kw", string.IsNullOrWhiteSpace(keyword) ? null : $"%{keyword}%"));

    public Partner? GetPartner(int partnerId) => _db.QueryFirst(
        "SELECT * FROM dbo.m_partner WHERE PartnerId = @id", MapPartner, ("@id", partnerId));

    public Partner? GetPartnerByCode(string code) => _db.QueryFirst(
        "SELECT * FROM dbo.m_partner WHERE PartnerCode = @code", MapPartner, ("@code", code));

    internal static Partner MapPartner(SqlDataReader r) => new()
    {
        PartnerId = r.GetInt("PartnerId"),
        PartnerCode = r.GetStr("PartnerCode"),
        PartnerName = r.GetStr("PartnerName"),
        PartnerKana = r.GetStrOrNull("PartnerKana"),
        PartnerType = r.GetStr("PartnerType"),
        IsIndividual = r.GetBool("IsIndividual"),
        PostalCode = r.GetStrOrNull("PostalCode"),
        Address = r.GetStrOrNull("Address"),
        Tel = r.GetStrOrNull("Tel"),
        Email = r.GetStrOrNull("Email"),
        ContactName = r.GetStrOrNull("ContactName"),
        InvoiceRegNo = r.GetStrOrNull("InvoiceRegNo"),
        ClosingDay = (byte)r.GetInt("ClosingDay"),
        PaymentMonths = (byte)r.GetInt("PaymentMonths"),
        PaymentDay = (byte)r.GetInt("PaymentDay"),
        BankName = r.GetStrOrNull("BankName"),
        BranchName = r.GetStrOrNull("BranchName"),
        AccountNumber = r.GetStrOrNull("AccountNumber"),
        AccountHolder = r.GetStrOrNull("AccountHolder"),
        Remarks = r.GetStrOrNull("Remarks"),
        IsActive = r.GetBool("IsActive"),
    };

    public int SavePartner(Partner p)
    {
        if (p.PartnerId == 0)
        {
            if (string.IsNullOrWhiteSpace(p.PartnerCode))
                p.PartnerCode = NextPartnerCode(p.PartnerType);

            return _db.InTransaction((con, tx) => Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.m_partner
                    (PartnerCode, PartnerName, PartnerKana, PartnerType, IsIndividual, PostalCode, Address,
                     Tel, Email, ContactName, InvoiceRegNo, ClosingDay, PaymentMonths, PaymentDay,
                     BankName, BranchName, AccountNumber, AccountHolder, Remarks, IsActive)
                VALUES
                    (@code, @name, @kana, @type, @ind, @zip, @addr,
                     @tel, @mail, @contact, @reg, @closing, @months, @payday,
                     @bank, @branch, @acno, @holder, @remarks, @active);
                SELECT SCOPE_IDENTITY();
                """,
                PartnerParams(p)));
        }

        _db.Execute(
            """
            UPDATE dbo.m_partner
            SET PartnerCode = @code, PartnerName = @name, PartnerKana = @kana, PartnerType = @type,
                IsIndividual = @ind, PostalCode = @zip, Address = @addr, Tel = @tel, Email = @mail,
                ContactName = @contact, InvoiceRegNo = @reg, ClosingDay = @closing,
                PaymentMonths = @months, PaymentDay = @payday, BankName = @bank, BranchName = @branch,
                AccountNumber = @acno, AccountHolder = @holder, Remarks = @remarks, IsActive = @active
            WHERE PartnerId = @id
            """,
            PartnerParams(p).Append(("@id", (object?)p.PartnerId)).ToArray());
        return p.PartnerId;
    }

    private static (string, object?)[] PartnerParams(Partner p) => new (string, object?)[]
    {
        ("@code", p.PartnerCode), ("@name", p.PartnerName), ("@kana", p.PartnerKana),
        ("@type", p.PartnerType), ("@ind", p.IsIndividual), ("@zip", p.PostalCode),
        ("@addr", p.Address), ("@tel", p.Tel), ("@mail", p.Email), ("@contact", p.ContactName),
        ("@reg", p.InvoiceRegNo), ("@closing", p.ClosingDay), ("@months", p.PaymentMonths),
        ("@payday", p.PaymentDay), ("@bank", p.BankName), ("@branch", p.BranchName),
        ("@acno", p.AccountNumber), ("@holder", p.AccountHolder), ("@remarks", p.Remarks),
        ("@active", p.IsActive),
    };

    /// <summary>
    /// 取引先コードの自動採番。種別ごとの頭文字 + 4 桁。
    /// 手で付けたコードと混ざっても衝突しないよう、既存の最大値の次を取る。
    /// </summary>
    public string NextPartnerCode(string partnerType)
    {
        var prefix = partnerType switch
        {
            "CUSTOMER" => "C",
            "SUPPLIER" => "S",
            "SUBCON" => "S",
            "TENANT" => "T",
            "BANK" => "B",
            "OWNER" => "O",
            _ => "P",
        };

        var max = _db.Scalar(
            """
            SELECT MAX(TRY_CAST(SUBSTRING(PartnerCode, 2, 10) AS INT))
            FROM dbo.m_partner
            WHERE PartnerCode LIKE @like AND LEN(PartnerCode) = 5
            """,
            ("@like", prefix + "[0-9][0-9][0-9][0-9]"));

        var next = max is null ? 1 : Convert.ToInt32(max) + 1;
        return $"{prefix}{next:0000}";
    }

    /*================ 勘定科目・税区分 ================*/

    public List<Account> GetAccounts(bool activeOnly = true) => _db.Query(
        $"SELECT * FROM dbo.m_account {(activeOnly ? "WHERE IsActive = 1" : "")} ORDER BY AccountCode",
        r => new Account
        {
            AccountId = r.GetInt("AccountId"),
            AccountCode = r.GetStr("AccountCode"),
            AccountName = r.GetStr("AccountName"),
            AccountType = r.GetStr("AccountType"),
            DebitCredit = r.GetStr("DebitCredit"),
            IsActive = r.GetBool("IsActive"),
        });

    public Account? GetAccountByCode(string code) => GetAccounts(false)
        .FirstOrDefault(a => a.AccountCode == code);

    public List<TaxClass> GetTaxClasses() => _db.Query(
        "SELECT * FROM dbo.m_tax_class ORDER BY TaxClassCode",
        r => new TaxClass
        {
            TaxClassId = r.GetInt("TaxClassId"),
            TaxClassCode = r.GetStr("TaxClassCode"),
            TaxClassName = r.GetStr("TaxClassName"),
            TaxRate = r.GetDec("TaxRate"),
            IsReduced = r.GetBool("IsReduced"),
            IsNonTaxable = r.GetBool("IsNonTaxable"),
        });

    /*================ 商品 ================*/

    public List<Item> GetItems(string? category = null, string? segmentCode = null, bool activeOnly = true)
        => _db.Query(
            """
            SELECT *
            FROM dbo.m_item
            WHERE (@cat IS NULL OR ItemCategory = @cat)
              AND (@seg IS NULL OR SegmentCode = @seg)
              AND (@active = 0 OR IsActive = 1)
            ORDER BY ItemCode
            """,
            MapItem,
            ("@cat", string.IsNullOrWhiteSpace(category) ? null : category),
            ("@seg", string.IsNullOrWhiteSpace(segmentCode) ? null : segmentCode),
            ("@active", activeOnly));

    public Item? GetItemByCode(string code) => _db.QueryFirst(
        "SELECT * FROM dbo.m_item WHERE ItemCode = @code", MapItem, ("@code", code));

    private static Item MapItem(SqlDataReader r) => new()
    {
        ItemId = r.GetInt("ItemId"),
        ItemCode = r.GetStr("ItemCode"),
        ItemName = r.GetStr("ItemName"),
        ItemCategory = r.GetStr("ItemCategory"),
        SegmentCode = r.GetStrOrNull("SegmentCode"),
        UnitName = r.GetStrOrNull("UnitName"),
        UnitPrice = r.GetDec("UnitPrice"),
        TaxClassId = r.GetIntOrNull("TaxClassId"),
        AccountId = r.GetIntOrNull("AccountId"),
        IsActive = r.GetBool("IsActive"),
    };

    public int SaveItem(Item item)
    {
        if (item.ItemId == 0)
        {
            return _db.InTransaction((con, tx) => Database.InsertReturningId(con, tx,
                """
                INSERT INTO dbo.m_item
                    (ItemCode, ItemName, ItemCategory, SegmentCode, UnitName, UnitPrice, TaxClassId, AccountId, IsActive)
                VALUES (@code, @name, @cat, @seg, @unit, @price, @tax, @account, @active);
                SELECT SCOPE_IDENTITY();
                """,
                ("@code", item.ItemCode), ("@name", item.ItemName), ("@cat", item.ItemCategory),
                ("@seg", item.SegmentCode), ("@unit", item.UnitName), ("@price", item.UnitPrice),
                ("@tax", item.TaxClassId), ("@account", item.AccountId), ("@active", item.IsActive)));
        }

        _db.Execute(
            """
            UPDATE dbo.m_item
            SET ItemCode = @code, ItemName = @name, ItemCategory = @cat, SegmentCode = @seg,
                UnitName = @unit, UnitPrice = @price, TaxClassId = @tax, AccountId = @account, IsActive = @active
            WHERE ItemId = @id
            """,
            ("@code", item.ItemCode), ("@name", item.ItemName), ("@cat", item.ItemCategory),
            ("@seg", item.SegmentCode), ("@unit", item.UnitName), ("@price", item.UnitPrice),
            ("@tax", item.TaxClassId), ("@account", item.AccountId), ("@active", item.IsActive),
            ("@id", item.ItemId));
        return item.ItemId;
    }

    /*================ 保証種別・点検計画 (⑤ で使うマスタ) ================*/

    public List<WarrantyType> GetWarrantyTypes() => _db.Query(
        "SELECT * FROM dbo.m_warranty_type ORDER BY WarrantyTypeId",
        r => new WarrantyType
        {
            WarrantyTypeId = r.GetInt("WarrantyTypeId"),
            WarrantyCode = r.GetStr("WarrantyCode"),
            WarrantyName = r.GetStr("WarrantyName"),
            WarrantyMonths = r.GetInt("WarrantyMonths"),
            IsStatutory = r.GetBool("IsStatutory"),
            Remarks = r.GetStrOrNull("Remarks"),
        });

    public List<InspectionPlan> GetInspectionPlans(bool activeOnly = true) => _db.Query(
        $"SELECT * FROM dbo.m_inspection_plan {(activeOnly ? "WHERE IsActive = 1" : "")} ORDER BY SortOrder",
        r => new InspectionPlan
        {
            PlanId = r.GetInt("PlanId"),
            PlanCode = r.GetStr("PlanCode"),
            PlanName = r.GetStr("PlanName"),
            ElapsedMonths = r.GetInt("ElapsedMonths"),
            IsFree = r.GetBool("IsFree"),
            StandardFee = r.GetDec("StandardFee"),
            SortOrder = r.GetInt("SortOrder"),
            IsActive = r.GetBool("IsActive"),
        });

    public List<CareService> GetCareServices(bool activeOnly = true) => _db.Query(
        $"SELECT * FROM dbo.m_care_service {(activeOnly ? "WHERE IsActive = 1" : "")} ORDER BY ServiceCode",
        r => new CareService
        {
            CareServiceId = r.GetInt("CareServiceId"),
            ServiceCode = r.GetStr("ServiceCode"),
            ServiceName = r.GetStr("ServiceName"),
            ServiceType = r.GetStr("ServiceType"),
            UnitPoint = r.GetInt("UnitPoint"),
            UnitPrice = r.GetDec("UnitPrice"),
            UnitName = r.GetStrOrNull("UnitName"),
            IsActive = r.GetBool("IsActive"),
        });
}
