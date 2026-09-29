namespace HousingErp.Core.Models;

/// <summary>
/// データベースに入っているコード値と、画面に出す日本語の対応。
///
/// コード値をそのまま画面に出さないための変換表。定義が 1 か所に集まっていれば、
/// 一覧・詳細・CSV のどこでも同じ文言になる。
/// </summary>
public static class Codes
{
    private static string Map(IReadOnlyDictionary<string, string> table, string? code)
        => code is not null && table.TryGetValue(code, out var name) ? name : (code ?? "");

    /// <summary>コードと表示名の組を、コンボボックスに流し込める形で返す。</summary>
    public static IEnumerable<KeyValuePair<string, string>> Pairs(IReadOnlyDictionary<string, string> table)
        => table;

    /*-------------------- 共通 --------------------*/

    public static readonly Dictionary<string, string> Roles = new()
    {
        ["ADMIN"] = "管理者",
        ["MANAGER"] = "管理職",
        ["STAFF"] = "一般",
        ["VIEWER"] = "参照のみ",
    };
    public static string RoleName(string? code) => Map(Roles, code);

    public static readonly Dictionary<string, string> PartnerTypes = new()
    {
        ["CUSTOMER"] = "顧客",
        ["SUPPLIER"] = "仕入先",
        ["SUBCON"] = "協力業者",
        ["TENANT"] = "テナント",
        ["BANK"] = "金融機関",
        ["OWNER"] = "オーナー",
    };
    public static string PartnerTypeName(string? code) => Map(PartnerTypes, code);

    public static readonly Dictionary<string, string> ItemCategories = new()
    {
        ["HOUSE"] = "住宅商品",
        ["OPTION"] = "オプション",
        ["LAND"] = "土地",
        ["RENT"] = "賃料",
        ["FEE"] = "各種費用",
        ["CARE"] = "介護サービス",
        ["REPAIR"] = "メンテナンス",
        ["OTHER"] = "その他",
    };
    public static string ItemCategoryName(string? code) => Map(ItemCategories, code);

    public static readonly Dictionary<string, string> AccountTypes = new()
    {
        ["ASSET"] = "資産",
        ["LIABILITY"] = "負債",
        ["EQUITY"] = "純資産",
        ["REVENUE"] = "収益",
        ["EXPENSE"] = "費用",
    };
    public static string AccountTypeName(string? code) => Map(AccountTypes, code);

    public static readonly Dictionary<string, string> ApprovalStatuses = new()
    {
        ["PENDING"] = "承認待ち",
        ["APPROVED"] = "承認済",
        ["REJECTED"] = "否認",
        ["CANCELED"] = "取下げ",
    };
    public static string ApprovalStatusName(string? code) => Map(ApprovalStatuses, code);

    public static readonly Dictionary<string, string> ApprovalActions = new()
    {
        ["REQUEST"] = "申請",
        ["APPROVE"] = "承認",
        ["REJECT"] = "否認",
        ["CANCEL"] = "取下げ",
    };
    public static string ApprovalActionName(string? code) => Map(ApprovalActions, code);

    public static readonly Dictionary<string, string> TargetTypes = new()
    {
        ["CONTRACT"] = "売買契約",
        ["PURCHASE"] = "発注",
        ["BUDGET"] = "実行予算",
        ["DEVELOP"] = "開発プロジェクト",
        ["TENANT"] = "テナント契約",
        ["LEASE"] = "賃貸借契約",
        ["CARE"] = "施設入居契約",
        ["REPAIR"] = "補修工事",
    };
    public static string TargetTypeName(string? code) => Map(TargetTypes, code);

    public static readonly Dictionary<string, string> CostTypes = new()
    {
        ["LAND"] = "土地",
        ["MATERIAL"] = "材料費",
        ["LABOR"] = "労務費",
        ["OUTSOURCE"] = "外注費",
        ["EXPENSE"] = "経費",
        ["OTHER"] = "その他",
    };
    public static string CostTypeName(string? code) => Map(CostTypes, code);

    /*-------------------- 会計 --------------------*/

    public static readonly Dictionary<string, string> InvoiceStatuses = new()
    {
        ["OPEN"] = "未入金",
        ["PARTIAL"] = "一部入金",
        ["PAID"] = "入金済",
        ["CANCELED"] = "取消",
    };
    public static string InvoiceStatusName(string? code) => Map(InvoiceStatuses, code);

    public static readonly Dictionary<string, string> PayableStatuses = new()
    {
        ["OPEN"] = "未払",
        ["PARTIAL"] = "一部支払",
        ["PAID"] = "支払済",
        ["CANCELED"] = "取消",
    };
    public static string PayableStatusName(string? code) => Map(PayableStatuses, code);

    public static readonly Dictionary<string, string> PaymentMethods = new()
    {
        ["TRANSFER"] = "振込",
        ["CASH"] = "現金",
        ["DEBIT"] = "口座振替",
        ["CHECK"] = "小切手",
    };
    public static string PaymentMethodName(string? code) => Map(PaymentMethods, code);

    public static readonly Dictionary<string, string> InvoiceSources = new()
    {
        ["CONTRACT"] = "売買契約",
        ["TENANT"] = "テナント賃料",
        ["LEASE"] = "賃料",
        ["CARE"] = "施設利用料",
        ["REPAIR"] = "補修工事",
        ["INSPECTION"] = "定期点検",
        ["OTHER"] = "その他",
    };
    public static string InvoiceSourceName(string? code) => Map(InvoiceSources, code);

    /*-------------------- ① 戸建 --------------------*/

    public static readonly Dictionary<string, string> LotStatuses = new()
    {
        ["PLAN"] = "計画中",
        ["SELLING"] = "販売中",
        ["RESERVED"] = "申込あり",
        ["CONTRACTED"] = "契約済",
        ["BUILDING"] = "建築中",
        ["DELIVERED"] = "引渡し済",
    };
    public static string LotStatusName(string? code) => Map(LotStatuses, code);

    public static readonly Dictionary<string, string> SaleTypes = new()
    {
        ["BUILT"] = "建売",
        ["ORDER"] = "注文",
        ["LANDONLY"] = "土地のみ",
    };
    public static string SaleTypeName(string? code) => Map(SaleTypes, code);

    public static readonly Dictionary<string, string> SubdivisionStatuses = new()
    {
        ["PLAN"] = "計画中",
        ["SELLING"] = "販売中",
        ["CLOSED"] = "完売",
    };
    public static string SubdivisionStatusName(string? code) => Map(SubdivisionStatuses, code);

    public static readonly Dictionary<string, string> LandStatuses = new()
    {
        ["PLAN"] = "検討中",
        ["CONTRACTED"] = "契約済",
        ["SETTLED"] = "決済済",
    };
    public static string LandStatusName(string? code) => Map(LandStatuses, code);

    public static readonly Dictionary<string, string> LeadSources = new()
    {
        ["WEB"] = "自社サイト",
        ["EVENT"] = "イベント・展示場",
        ["REFERRAL"] = "紹介",
        ["PORTAL"] = "住宅ポータル",
        ["WALKIN"] = "飛び込み来場",
    };
    public static string LeadSourceName(string? code) => Map(LeadSources, code);

    public static readonly Dictionary<string, string> LeadStatuses = new()
    {
        ["OPEN"] = "追客中",
        ["NEGOTIATE"] = "商談中",
        ["CONTRACTED"] = "成約",
        ["LOST"] = "失注",
    };
    public static string LeadStatusName(string? code) => Map(LeadStatuses, code);

    public static readonly Dictionary<string, string> VisitTypes = new()
    {
        ["SHOWROOM"] = "展示場来場",
        ["SITE"] = "現地案内",
        ["ONLINE"] = "オンライン商談",
        ["CALL"] = "電話",
        ["VISIT"] = "訪問",
    };
    public static string VisitTypeName(string? code) => Map(VisitTypes, code);

    public static readonly Dictionary<string, string> ContractStatuses = new()
    {
        ["DRAFT"] = "作成中",
        ["PENDING"] = "承認待ち",
        ["APPROVED"] = "承認済",
        ["DELIVERED"] = "引渡し済",
        ["CANCELED"] = "解約",
    };
    public static string ContractStatusName(string? code) => Map(ContractStatuses, code);

    public static readonly Dictionary<string, string> ContractTypes = new()
    {
        ["SALE"] = "売買契約",
        ["BUILD"] = "建築請負契約",
    };
    public static string ContractTypeName(string? code) => Map(ContractTypes, code);

    public static readonly Dictionary<string, string> ScheduleTypes = new()
    {
        ["DEPOSIT"] = "手付金",
        ["INTERIM"] = "中間金",
        ["FINAL"] = "最終金",
        ["LOAN"] = "ローン実行",
        ["OPTION"] = "オプション精算",
    };
    public static string ScheduleTypeName(string? code) => Map(ScheduleTypes, code);

    public static readonly Dictionary<string, string> ScheduleStatuses = new()
    {
        ["PLAN"] = "予定",
        ["BILLED"] = "請求済",
        ["RECEIVED"] = "入金済",
    };
    public static string ScheduleStatusName(string? code) => Map(ScheduleStatuses, code);

    public static readonly Dictionary<string, string> ConstructionStatuses = new()
    {
        ["PLAN"] = "着工前",
        ["STARTED"] = "施工中",
        ["INSPECTION"] = "検査中",
        ["COMPLETED"] = "完成",
    };
    public static string ConstructionStatusName(string? code) => Map(ConstructionStatuses, code);

    public static readonly Dictionary<string, string> PurchaseStatuses = new()
    {
        ["DRAFT"] = "作成中",
        ["PENDING"] = "承認待ち",
        ["APPROVED"] = "承認済",
        ["DELIVERED"] = "納品済",
        ["CLOSED"] = "完了",
        ["CANCELED"] = "取消",
    };
    public static string PurchaseStatusName(string? code) => Map(PurchaseStatuses, code);

    public static readonly Dictionary<string, string> BudgetStatuses = new()
    {
        ["DRAFT"] = "作成中",
        ["PENDING"] = "承認待ち",
        ["APPROVED"] = "承認済",
    };
    public static string BudgetStatusName(string? code) => Map(BudgetStatuses, code);

    /*-------------------- ② モール開発 --------------------*/

    public static readonly Dictionary<string, string> DevStatuses = new()
    {
        ["PLAN"] = "構想",
        ["PENDING"] = "承認待ち",
        ["APPROVED"] = "承認済",
        ["LAND"] = "用地取得中",
        ["DESIGN"] = "設計中",
        ["BUILDING"] = "施工中",
        ["OPENED"] = "開業済",
        ["CLOSED"] = "終了",
    };
    public static string DevStatusName(string? code) => Map(DevStatuses, code);

    public static readonly Dictionary<string, string> FundingTypes = new()
    {
        ["LOAN"] = "借入",
        ["BOND"] = "社債",
        ["EQUITY"] = "出資",
        ["SUBSIDY"] = "補助金",
        ["INTERNAL"] = "自己資金",
    };
    public static string FundingTypeName(string? code) => Map(FundingTypes, code);

    public static readonly Dictionary<string, string> UnitStatuses = new()
    {
        ["VACANT"] = "空き",
        ["OCCUPIED"] = "入居中",
        ["RESERVED"] = "契約手続中",
        ["CLOSED"] = "閉鎖",
    };
    public static string UnitStatusName(string? code) => Map(UnitStatuses, code);

    public static readonly Dictionary<string, string> TenantStatuses = new()
    {
        ["DRAFT"] = "作成中",
        ["PENDING"] = "承認待ち",
        ["APPROVED"] = "承認済",
        ["ACTIVE"] = "契約中",
        ["TERMINATED"] = "解約済",
    };
    public static string TenantStatusName(string? code) => Map(TenantStatuses, code);

    /*-------------------- ③ 賃貸 --------------------*/

    public static readonly Dictionary<string, string> BuildingTypes = new()
    {
        ["APARTMENT"] = "アパート",
        ["MANSION"] = "マンション",
        ["HOUSE"] = "戸建賃貸",
        ["OFFICE"] = "事務所",
    };
    public static string BuildingTypeName(string? code) => Map(BuildingTypes, code);

    public static readonly Dictionary<string, string> ManageTypes = new()
    {
        ["OWNED"] = "自社保有",
        ["SUBLEASE"] = "サブリース",
        ["MANAGE"] = "管理受託",
    };
    public static string ManageTypeName(string? code) => Map(ManageTypes, code);

    public static readonly Dictionary<string, string> RoomStatuses = new()
    {
        ["VACANT"] = "空室",
        ["OCCUPIED"] = "入居中",
        ["RESERVED"] = "申込あり",
        ["REPAIR"] = "原状回復中",
    };
    public static string RoomStatusName(string? code) => Map(RoomStatuses, code);

    public static readonly Dictionary<string, string> ScreeningResults = new()
    {
        ["PENDING"] = "審査中",
        ["PASSED"] = "承認",
        ["REJECTED"] = "否決",
    };
    public static string ScreeningResultName(string? code) => Map(ScreeningResults, code);

    public static readonly Dictionary<string, string> LeaseStatuses = new()
    {
        ["DRAFT"] = "作成中",
        ["PENDING"] = "承認待ち",
        ["APPROVED"] = "承認済",
        ["ACTIVE"] = "入居中",
        ["TERMINATED"] = "解約済",
    };
    public static string LeaseStatusName(string? code) => Map(LeaseStatuses, code);

    public static readonly Dictionary<string, string> TerminationStatuses = new()
    {
        ["NOTICE"] = "解約予告",
        ["MOVEOUT"] = "退去済",
        ["SETTLED"] = "精算済",
    };
    public static string TerminationStatusName(string? code) => Map(TerminationStatuses, code);

    /*-------------------- ④ 高齢者施設 --------------------*/

    public static readonly Dictionary<string, string> FacilityTypes = new()
    {
        ["SERVICED"] = "サービス付き高齢者向け住宅",
        ["PAID_NURSING"] = "介護付有料老人ホーム",
        ["PAID_RESID"] = "住宅型有料老人ホーム",
        ["GROUP_HOME"] = "グループホーム",
    };
    public static string FacilityTypeName(string? code) => Map(FacilityTypes, code);

    public static readonly Dictionary<string, string> CareRoomTypes = new()
    {
        ["SINGLE"] = "個室",
        ["COUPLE"] = "夫婦室",
        ["CARE"] = "介護居室",
    };
    public static string CareRoomTypeName(string? code) => Map(CareRoomTypes, code);

    public static readonly Dictionary<string, string> CareLevels = new()
    {
        ["SELF"] = "自立",
        ["SUPPORT1"] = "要支援1",
        ["SUPPORT2"] = "要支援2",
        ["CARE1"] = "要介護1",
        ["CARE2"] = "要介護2",
        ["CARE3"] = "要介護3",
        ["CARE4"] = "要介護4",
        ["CARE5"] = "要介護5",
    };
    public static string CareLevelName(string? code) => Map(CareLevels, code);

    public static readonly Dictionary<string, string> ResidentStatuses = new()
    {
        ["ACTIVE"] = "入居中",
        ["LEFT"] = "退去",
        ["DECEASED"] = "逝去",
    };
    public static string ResidentStatusName(string? code) => Map(ResidentStatuses, code);

    public static readonly Dictionary<string, string> CareServiceTypes = new()
    {
        ["INSURED"] = "介護保険",
        ["PRIVATE"] = "自費",
    };
    public static string CareServiceTypeName(string? code) => Map(CareServiceTypes, code);

    public static readonly Dictionary<string, string> ShiftTypes = new()
    {
        ["DAY"] = "日勤",
        ["EVENING"] = "遅番",
        ["NIGHT"] = "夜勤",
        ["OFF"] = "休み",
    };
    public static string ShiftTypeName(string? code) => Map(ShiftTypes, code);

    /*-------------------- ⑤ アフター --------------------*/

    public static readonly Dictionary<string, string> InspectionStatuses = new()
    {
        ["SCHEDULED"] = "予定",
        ["CONTACTED"] = "日程調整中",
        ["DONE"] = "実施済",
        ["SKIPPED"] = "見送り",
    };
    public static string InspectionStatusName(string? code) => Map(InspectionStatuses, code);

    public static readonly Dictionary<string, string> CheckResults = new()
    {
        ["OK"] = "異常なし",
        ["NG"] = "要是正",
        ["NA"] = "対象外",
    };
    public static string CheckResultName(string? code) => Map(CheckResults, code);

    public static readonly Dictionary<string, string> ReceiveTypes = new()
    {
        ["CALL"] = "電話",
        ["WEB"] = "Web受付",
        ["INSPECTION"] = "点検時",
        ["VISIT"] = "訪問時",
    };
    public static string ReceiveTypeName(string? code) => Map(ReceiveTypes, code);

    public static readonly Dictionary<string, string> Severities = new()
    {
        ["HIGH"] = "高",
        ["MIDDLE"] = "中",
        ["LOW"] = "低",
    };
    public static string SeverityName(string? code) => Map(Severities, code);

    public static readonly Dictionary<string, string> DefectStatuses = new()
    {
        ["RECEIVED"] = "受付",
        ["SURVEY"] = "調査中",
        ["REPAIRING"] = "補修中",
        ["DONE"] = "完了",
        ["REJECTED"] = "対象外",
    };
    public static string DefectStatusName(string? code) => Map(DefectStatuses, code);

    public static readonly Dictionary<string, string> RepairStatuses = new()
    {
        ["DRAFT"] = "作成中",
        ["PENDING"] = "承認待ち",
        ["APPROVED"] = "承認済",
        ["WORKING"] = "施工中",
        ["COMPLETED"] = "完了",
        ["CANCELED"] = "取消",
    };
    public static string RepairStatusName(string? code) => Map(RepairStatuses, code);
}
