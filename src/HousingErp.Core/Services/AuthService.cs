using HousingErp.Core.Data;
using HousingErp.Core.Models;

namespace HousingErp.Core.Services;

/// <summary>ログインと、ログイン中の利用者が持つ権限の判定。</summary>
public sealed class AuthService
{
    private readonly Database _db;

    public AuthService(Database db) => _db = db;

    /// <summary>ログイン中の利用者。未ログインなら null。</summary>
    public User? CurrentUser { get; private set; }

    private Dictionary<string, Feature> _features = new();

    /// <summary>
    /// ログイン。成功したら CurrentUser が入る。
    /// 失敗の理由 (ID が無い / パスワード違い / 停止中) は画面に出しすぎないよう
    /// 同じ文言にまとめる。
    /// </summary>
    public (bool Ok, string? Error) Login(string loginId, string password)
    {
        if (string.IsNullOrWhiteSpace(loginId)) return (false, "ログインIDを入力してください。");
        if (string.IsNullOrEmpty(password)) return (false, "パスワードを入力してください。");

        var user = FindByLoginId(loginId);
        if (user is null || !PasswordHasher.Verify(password, user.PasswordHash))
            return (false, "ログインIDまたはパスワードが違います。");

        if (!user.IsActive)
            return (false, "このアカウントは使用できません。管理者にお問い合わせください。");

        _db.Execute("UPDATE dbo.m_user SET LastLoginAt = SYSDATETIME() WHERE UserId = @id",
                    ("@id", user.UserId));

        CurrentUser = user;
        LoadFeatures(user.RoleCode);
        return (true, null);
    }

    public void Logout()
    {
        CurrentUser = null;
        _features = new Dictionary<string, Feature>();
    }

    public User? FindByLoginId(string loginId) => _db.QueryFirst(
        """
        SELECT u.*, ISNULL(d.DepartmentName, N'') AS DepartmentName
        FROM dbo.m_user u
        LEFT JOIN dbo.m_department d ON d.DepartmentId = u.DepartmentId
        WHERE u.LoginId = @loginId
        """,
        MapUser, ("@loginId", loginId));

    internal static User MapUser(Microsoft.Data.SqlClient.SqlDataReader r) => new()
    {
        UserId = r.GetInt("UserId"),
        LoginId = r.GetStr("LoginId"),
        UserName = r.GetStr("UserName"),
        UserKana = r.GetStrOrNull("UserKana"),
        PasswordHash = r.GetStr("PasswordHash"),
        DepartmentId = r.GetIntOrNull("DepartmentId"),
        DepartmentName = r.HasColumn("DepartmentName") ? r.GetStr("DepartmentName") : "",
        RoleCode = r.GetStr("RoleCode"),
        Email = r.GetStrOrNull("Email"),
        ApprovalLimit = r.GetDec("ApprovalLimit"),
        IsActive = r.GetBool("IsActive"),
        LastLoginAt = r.GetDateOrNull("LastLoginAt"),
    };

    private void LoadFeatures(string roleCode)
    {
        var list = _db.Query(
            """
            SELECT f.FeatureCode, f.FeatureName, f.SegmentCode, f.SortOrder,
                   ISNULL(rf.CanView, 0) AS CanView, ISNULL(rf.CanEdit, 0) AS CanEdit
            FROM dbo.m_feature f
            LEFT JOIN dbo.m_role_feature rf
                   ON rf.FeatureCode = f.FeatureCode AND rf.RoleCode = @role
            ORDER BY f.SortOrder
            """,
            r => new Feature
            {
                FeatureCode = r.GetStr("FeatureCode"),
                FeatureName = r.GetStr("FeatureName"),
                SegmentCode = r.GetStrOrNull("SegmentCode"),
                SortOrder = r.GetInt("SortOrder"),
                CanView = r.GetBool("CanView"),
                CanEdit = r.GetBool("CanEdit"),
            },
            ("@role", roleCode));

        _features = list.ToDictionary(f => f.FeatureCode, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>ログイン中の利用者が見られる機能の一覧 (メニュー構築に使う)。</summary>
    public IReadOnlyList<Feature> VisibleFeatures =>
        _features.Values.Where(f => f.CanView).OrderBy(f => f.SortOrder).ToList();

    public bool CanView(string featureCode) =>
        _features.TryGetValue(featureCode, out var f) && f.CanView;

    public bool CanEdit(string featureCode) =>
        _features.TryGetValue(featureCode, out var f) && f.CanEdit;

    /// <summary>
    /// その金額を決裁できるか。管理者は無制限。
    /// 承認ルートを組み立てるときの判定にも使う。
    /// </summary>
    public bool CanApprove(decimal amount)
    {
        var u = CurrentUser;
        if (u is null) return false;
        if (u.IsAdmin) return true;
        return u.RoleCode == "MANAGER" && u.ApprovalLimit >= amount;
    }

    /// <summary>パスワード変更。現在のパスワードが合っていなければ変更しない。</summary>
    public (bool Ok, string? Error) ChangePassword(int userId, string currentPassword, string newPassword)
    {
        var user = _db.QueryFirst("SELECT * FROM dbo.m_user WHERE UserId = @id", MapUser, ("@id", userId));
        if (user is null) return (false, "利用者が見つかりません。");
        if (!PasswordHasher.Verify(currentPassword, user.PasswordHash))
            return (false, "現在のパスワードが違います。");

        var strength = PasswordHasher.ValidateStrength(newPassword);
        if (strength is not null) return (false, strength);

        _db.Execute("UPDATE dbo.m_user SET PasswordHash = @hash WHERE UserId = @id",
                    ("@hash", PasswordHasher.Create(newPassword)), ("@id", userId));
        return (true, null);
    }

    /// <summary>管理者によるパスワード初期化。現在のパスワードは要求しない。</summary>
    public (bool Ok, string? Error) ResetPassword(int userId, string newPassword)
    {
        var strength = PasswordHasher.ValidateStrength(newPassword);
        if (strength is not null) return (false, strength);

        var rows = _db.Execute("UPDATE dbo.m_user SET PasswordHash = @hash WHERE UserId = @id",
                               ("@hash", PasswordHasher.Create(newPassword)), ("@id", userId));
        return rows > 0 ? (true, null) : (false, "利用者が見つかりません。");
    }
}
