using HousingErp.Core.Data;
using HousingErp.Core.Services;

namespace HousingErp.App;

/// <summary>
/// アプリ全体で使うサービスをまとめた入れ物。
///
/// 画面からは Services.Current 経由で触る。DI コンテナを入れるほどの規模ではないので、
/// 起動時に 1 度だけ組み立てて使い回す。
/// </summary>
public sealed class AppServices
{
    public static AppServices Current { get; private set; } = null!;

    private AppServices(AppSettings settings)
    {
        Settings = settings;
        Db = new Database(settings.ConnectionString);

        Auth = new AuthService(Db);
        Audit = new AuditService(Db, Auth);
        Master = new MasterService(Db);
        Approval = new ApprovalService(Db, Auth);
        Journals = new JournalService(Db);
        Invoices = new InvoiceService(Db, Master);
        Receipts = new ReceiptService(Db, Master);
        Payables = new PayableService(Db, Master);

        Housing = new HousingService(Db);
        Contracts = new SalesContractService(Db, Master, Approval, Invoices);
        Constructions = new ConstructionService(Db, Master, Approval, Payables);
        Development = new DevelopmentService(Db, Master, Approval, Invoices);
        Rental = new RentalService(Db, Master, Approval, Invoices);
        Care = new CareFacilityService(Db, Master, Approval, Invoices);
        After = new AfterService(Db, Master, Approval, Invoices);
        Dashboard = new DashboardService(Db);
    }

    public static AppServices Initialize(AppSettings settings) => Current = new AppServices(settings);

    public AppSettings Settings { get; }
    public Database Db { get; }

    public AuthService Auth { get; }
    public AuditService Audit { get; }
    public MasterService Master { get; }
    public ApprovalService Approval { get; }
    public JournalService Journals { get; }
    public InvoiceService Invoices { get; }
    public ReceiptService Receipts { get; }
    public PayableService Payables { get; }

    public HousingService Housing { get; }
    public SalesContractService Contracts { get; }
    public ConstructionService Constructions { get; }
    public DevelopmentService Development { get; }
    public RentalService Rental { get; }
    public CareFacilityService Care { get; }
    public AfterService After { get; }
    public DashboardService Dashboard { get; }

    /// <summary>ログイン中の利用者 ID。未ログインなら 0。</summary>
    public int UserId => Auth.CurrentUser?.UserId ?? 0;

    public string UserName => Auth.CurrentUser?.UserName ?? "";
}
