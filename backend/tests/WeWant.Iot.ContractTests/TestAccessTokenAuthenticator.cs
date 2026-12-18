using WeWant.Iot.Framework.Http;

namespace WeWant.Iot.ContractTests;

internal sealed class TestAccessTokenAuthenticator : IAccessTokenAuthenticator
{
    internal const string ValidToken = "contract-test-access-token";
    internal const string ForeignTenantToken = "contract-test-foreign-tenant-token";
    internal const string PasswordChangeRequiredToken = "contract-test-password-change-required-token";

    internal static readonly AccessTokenPrincipal Principal = new(
        Guid.Parse("11111111-1111-7111-8111-111111111111"),
        Guid.Parse(ContractTestHost.TenantId),
        Guid.Parse("22222222-2222-7222-8222-222222222222"),
        PasswordChangeRequired: false);

    private static readonly AccessTokenPrincipal ForeignTenantPrincipal = new(
        Principal.AccountId,
        Guid.Parse("33333333-3333-7333-8333-333333333333"),
        Principal.SessionId,
        PasswordChangeRequired: false);

    private static readonly AccessTokenPrincipal PasswordChangeRequiredPrincipal = new(
        Principal.AccountId,
        Principal.TenantId,
        Principal.SessionId,
        PasswordChangeRequired: true);

    public ValueTask<AccessTokenAuthenticationResult> AuthenticateAsync(
        string accessToken,
        CancellationToken cancellationToken)
    {
        if (string.Equals(accessToken, ValidToken, StringComparison.Ordinal))
        {
            return ValueTask.FromResult(AccessTokenAuthenticationResult.Success(Principal));
        }

        if (string.Equals(accessToken, ForeignTenantToken, StringComparison.Ordinal))
        {
            return ValueTask.FromResult(AccessTokenAuthenticationResult.Success(ForeignTenantPrincipal));
        }

        if (string.Equals(accessToken, PasswordChangeRequiredToken, StringComparison.Ordinal))
        {
            return ValueTask.FromResult(AccessTokenAuthenticationResult.Success(PasswordChangeRequiredPrincipal));
        }

        return ValueTask.FromResult(AccessTokenAuthenticationResult.Failed());
    }
}
