using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WeWant.Iot.Kernel.Codes;
using WeWant.Iot.PlatformGovernance.Adapters.Identity;
using WeWant.Iot.PlatformGovernance.Adapters.Passwords;
using WeWant.Iot.PlatformGovernance.Domain.Accounts;
using WeWant.Iot.PlatformGovernance.Domain.Auditing;
using WeWant.Iot.PlatformGovernance.Domain.Credentials;
using WeWant.Iot.PlatformGovernance.Domain.Passwords;
using WeWant.Iot.PlatformGovernance.Persistence;

namespace WeWant.Iot.PlatformGovernance.Features.Bootstrap;

/// <summary>
/// 引导管理员用例：仅在账号表为空时创建账号、本地凭据、变更审计与来源为 bootstrap 的安全事件，
/// 四类写入经同一工作单元提交；并发冲突按“已初始化”幂等处理。
/// </summary>
internal sealed class BootstrapAdminService(
    PlatformGovernanceDbContext dbContext,
    IUnitOfWork unitOfWork,
    IPasswordHasher passwordHasher,
    IIdentityGenerator identity,
    PasswordPolicy passwordPolicy,
    TimeProvider timeProvider)
{
    public async Task<BootstrapAdminResult> EnsureCreatedAsync(
        BootstrapAdminCommand command,
        CancellationToken cancellationToken)
    {
        if (await dbContext.Accounts.AnyAsync(cancellationToken))
        {
            return BootstrapAdminResult.Skipped();
        }

        if (string.IsNullOrWhiteSpace(command.Username))
        {
            return BootstrapAdminResult.Invalid("username-missing");
        }

        if (!AccountUsername.TryNormalize(command.Username, out var username))
        {
            return BootstrapAdminResult.Invalid("username-invalid");
        }

        if (command.Password is null)
        {
            return BootstrapAdminResult.Invalid("password-missing");
        }

        var policy = passwordPolicy.EvaluateForAccount(command.Password, username);
        if (!policy.IsValid)
        {
            return BootstrapAdminResult.Invalid(policy.Violation switch
            {
                PasswordPolicyViolation.TooShort => "password-too-short",
                PasswordPolicyViolation.TooLong => "password-too-long",
                PasswordPolicyViolation.Blocked => "password-blocked",
                PasswordPolicyViolation.Unchanged => "password-unchanged",
                _ => throw new ArgumentOutOfRangeException(
                    nameof(policy),
                    policy.Violation,
                    "密码策略返回了未知的拒绝原因。"),
            });
        }

        var passwordHash = await passwordHasher.HashAsync(policy.NormalizedPassword, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var displayName = string.IsNullOrWhiteSpace(command.DisplayName)
            ? username
            : command.DisplayName.Trim();

        var account = Account.Create(
            identity.NewId(),
            command.TenantId,
            username,
            displayName,
            now);
        var credential = LocalCredential.CreateBootstrap(
            account.Id,
            command.TenantId,
            passwordHash,
            now);

        dbContext.Accounts.Add(account);
        dbContext.LocalCredentials.Add(credential);
        dbContext.ChangeAudits.Add(ChangeAudit.Create(
            identity.NewId(),
            command.TenantId,
            now,
            actorAccountId: null,
            ChangeAuditObjectType.Account,
            account.Id,
            ChangeAuditAction.Created,
            AccountCreatedChanges(account)));
        dbContext.ChangeAudits.Add(ChangeAudit.Create(
            identity.NewId(),
            command.TenantId,
            now,
            actorAccountId: null,
            ChangeAuditObjectType.LocalCredential,
            account.Id,
            ChangeAuditAction.Created,
            CredentialCreatedChanges(credential)));
        dbContext.SecurityEvents.Add(SecurityEvent.Create(
            identity.NewId(),
            command.TenantId,
            now,
            SecurityEventType.BootstrapAdminCreated,
            SecurityEventOutcome.Success,
            account.Id,
            SecurityEventSource.Bootstrap));

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DuplicateAccountException)
        {
            return BootstrapAdminResult.Skipped();
        }

        return BootstrapAdminResult.Created();
    }

    private static string AccountCreatedChanges(Account account) =>
        JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["username"] = FieldChange(null, account.Username),
            ["displayName"] = FieldChange(null, account.DisplayName),
            ["status"] = FieldChange(null, StableCodes.ToCode(account.Status)),
            ["disabledAt"] = FieldChange(null, account.DisabledAt),
            ["createdAt"] = FieldChange(null, account.CreatedAt),
            ["updatedAt"] = FieldChange(null, account.UpdatedAt),
        });

    private static string CredentialCreatedChanges(LocalCredential credential) =>
        JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["passwordHash"] = new { masked = true },
            ["mustChangePassword"] = FieldChange(null, credential.MustChangePassword),
            ["passwordChangedAt"] = FieldChange(null, credential.PasswordChangedAt),
            ["failedAttemptCount"] = FieldChange(null, credential.FailedAttemptCount),
            ["backoffUntil"] = FieldChange(null, credential.BackoffUntil),
            ["disabledAt"] = FieldChange(null, credential.DisabledAt),
        });

    private static object FieldChange(object? before, object? after) => new { before, after };
}
