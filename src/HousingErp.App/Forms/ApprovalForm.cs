namespace HousingErp.App.Forms;

/// <summary>
/// 承認一覧。
///
/// 自分に回ってきた申請を承認・否認する。承認の結果は、元の伝票 (契約・発注・補修など) の
/// 状態にも反映する必要があるため、対象種別ごとに担当サービスへ通知する。
/// </summary>
public sealed class ApprovalForm : ListFormBase
{
    private readonly ComboBox _mode;

    public ApprovalForm() : base("APPROVAL", "承認一覧")
    {
        AddButton("承認", (_, _) => Decide(approve: true));
        AddButton("否認", (_, _) => Decide(approve: false));
        AddButton("履歴を見る", (_, _) => ShowHistory());
        AddStandardButtons();

        _mode = AddFilterCombo("表示", new List<Ui.Choice>
        {
            new("PENDING", "自分の承認待ち"),
            new("MINE", "自分が出した申請"),
        }, 160);

        AddColumn("申請日時", nameof(ApprovalTask.RequestedAt), 130, "yyyy/MM/dd HH:mm");
        AddColumn("種別", nameof(ApprovalTask.TargetTypeName), 110);
        AddColumn("伝票番号", nameof(ApprovalTask.TargetNo), 120);
        AddColumn("件名", nameof(ApprovalTask.Title), 380);
        AddMoneyColumn("金額", nameof(ApprovalTask.Amount), 120);
        AddColumn("段階", nameof(ApprovalTask.StepName), 130);
        AddColumn("申請者", nameof(ApprovalTask.RequestedByName), 100);
        AddColumn("状態", nameof(ApprovalTask.StatusName), 90);
    }

    protected override void LoadData()
    {
        var rows = Value(_mode) == "MINE"
            ? App.Approval.MyRequests()
            : App.Approval.MyPendingTasks();

        Bind(rows, Value(_mode) == "MINE" ? "自分が申請したもの" : "承認するとその場で伝票の状態が変わります");
    }

    protected override void OnEditSelected() => ShowHistory();

    private void Decide(bool approve)
    {
        var task = RequireSelection<ApprovalTask>();
        if (task is null) return;

        if (task.Status != "PENDING")
        {
            Ui.Warn(this, "この申請は既に処理されています。");
            return;
        }

        var user = App.Auth.CurrentUser!;
        if (approve && !App.Auth.CanApprove(task.Amount))
        {
            Ui.Warn(this,
                $"この金額 ({task.Amount:N0} 円) は決裁限度額 ({user.ApprovalLimit:N0} 円) を超えています。\n" +
                "上位の決裁者に承認を依頼してください。");
            return;
        }

        var dialog = new EditDialog(approve ? "承認" : "否認", 520);
        dialog.AddReadOnly("伝票番号", task.TargetNo);
        dialog.AddReadOnly("件名", task.Title);
        dialog.AddReadOnly("金額", $"{task.Amount:N0} 円");
        var comment = dialog.AddMemo("コメント", approve ? "" : "", 70);
        if (!approve) dialog.Require("コメント", () => !string.IsNullOrWhiteSpace(comment.Text));

        if (!dialog.Ask(this)) return;

        Run(() =>
        {
            var outcome = approve
                ? App.Approval.Approve(task.TaskId, user.UserId, EditDialog.TextOf(comment))
                : App.Approval.Reject(task.TaskId, user.UserId, EditDialog.TextOf(comment));

            ApplyToDocument(task.TargetType, task.TargetId, outcome);
            App.Audit.Log(approve ? "APPROVE" : "REJECT", FeatureCode, task.TargetType, task.TargetId, task.TargetNo);

            SetStatus(outcome switch
            {
                ApprovalOutcome.Completed => $"{task.TargetNo} を承認しました。最終承認まで完了しています。",
                ApprovalOutcome.NextStep => $"{task.TargetNo} を承認しました。次の承認者へ回ります。",
                _ => $"{task.TargetNo} を否認しました。",
            });
        });
    }

    /// <summary>承認結果を、元の伝票へ反映する。</summary>
    private void ApplyToDocument(string targetType, int targetId, ApprovalOutcome outcome)
    {
        switch (targetType)
        {
            case "CONTRACT": App.Contracts.ApplyApproval(targetId, outcome); break;
            case "PURCHASE": App.Constructions.ApplyOrderApproval(targetId, outcome); break;
            case "BUDGET": App.Constructions.ApplyBudgetApproval(targetId, outcome); break;
            case "DEVELOP": App.Development.ApplyProjectApproval(targetId, outcome); break;
            case "TENANT": App.Development.ApplyTenantApproval(targetId, outcome); break;
            case "LEASE": App.Rental.ApplyLeaseApproval(targetId, outcome); break;
            case "CARE": App.Care.ApplyContractApproval(targetId, outcome); break;
            case "REPAIR": App.After.ApplyRepairApproval(targetId, outcome); break;
        }
    }

    private void ShowHistory()
    {
        var task = RequireSelection<ApprovalTask>();
        if (task is null) return;

        var history = App.Approval.GetHistory(task.TargetType, task.TargetId);
        var text = history.Count == 0
            ? "履歴がありません。"
            : string.Join("\n", history.Select(h =>
                $"{h.ActedAt:yyyy/MM/dd HH:mm}  {h.ActionName}  {h.ActedByName}  {h.Comment}".TrimEnd()));

        Ui.Info(this, $"【{task.TargetNo}】{task.Title}\n\n{text}");
    }
}
