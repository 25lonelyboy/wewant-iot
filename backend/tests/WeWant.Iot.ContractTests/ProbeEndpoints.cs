using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using WeWant.Iot.Framework.Http;
using WeWant.Iot.Kernel.Codes;
using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.ContractTests;

/// <summary>
/// 仅测试端点：用假资源把成功形状与各类失败形状打到 HTTP 边界，不含任何业务语义；
/// 普通探针显式匿名，另设默认受保护端点验证认证默认策略。
/// </summary>
internal static class ProbeEndpoints
{
    internal const string Route = "/api/v1/probes";
    internal const string ValidationRoute = Route + "/validate";
    internal const string MissingRoute = Route + "/missing";
    internal const string ConflictRoute = Route + "/conflict";
    internal const string FailureRoute = Route + "/boom";
    internal const string ThrottledRoute = Route + "/throttled";
    internal const string RejectedBodyRouteTemplate = Route + "/rejected/{status:int}";
    internal const string AckRouteTemplate = Route + "/{id:guid}/ack";
    internal const string ProtectedRoute = Route + "/protected";
    internal const string ProtectedPostRoute = Route + "/protected-post";
    internal const string DeclaredFailureRoute = Route + "/declared-failures";
    internal const string DeclaredAnonymousRoute = Route + "/declared-anonymous";
    internal const string PasswordChangeAllowedRoute = Route + "/password-change-allowed";
    internal const string DefaultPolicyRoute = Route + "/default-policy";
    internal const string AnonymousRoute = Route + "/anonymous";

    internal static string AckPath(Guid id) => $"{Route}/{id}/ack";

    internal static string RejectedBodyPath(int statusCode) => $"{Route}/rejected/{statusCode}";

    internal static readonly Guid CreatedProbeId = Guid.Parse("4a7c9e1b-2d6f-4b8a-9c3d-5e1f7a2b3c4d");

    public static WebApplication MapProbeEndpoints(this WebApplication app)
    {
        app.MapGet($"{Route}/{{id:guid}}", (Guid id) => Results.Ok(Probe(id))).AllowAnonymous();
        app.MapPost(Route, (ProbeRequest request, HttpContext http) =>
            Result.Ok(new Probe(
                CreatedProbeId,
                request.Name,
                request.State,
                null,
                new DateOnly(2026, 3, 5),
                new TimeOnly(8, 30, 15, 500),
                request.SampledAt)).ToCreatedResponse(http, $"{Route}/{CreatedProbeId}")).AllowAnonymous();
        app.MapPost(AckRouteTemplate, (HttpContext http) => Result.Ok().ToResponse(http)).AllowAnonymous();
        app.MapGet(MissingRoute, (HttpContext http) =>
            Result.Fail<Probe>(new Error(
                ErrorType.NotFound,
                "device_assets.probe_not_found",
                "Probe DEV-0001 does not exist.")).ToResponse(http)).AllowAnonymous();
        app.MapGet(ConflictRoute, (HttpContext http) =>
            Result.Fail<Probe>(new Error(
                ErrorType.Conflict,
                "device_assets.probe_code_taken",
                "Probe code DEV-0001 is already taken.")).ToResponse(http)).AllowAnonymous();
        app.MapPost(ValidationRoute, (ProbeRequest _, HttpContext http) =>
            Result.Fail(new Error(
                ErrorType.Validation,
                "device_assets.probe_code_required",
                "Code is required.",
                new Dictionary<string, string[]> { ["name"] = ["Code is required."] })).ToResponse(http)).AllowAnonymous();
        app.MapGet(FailureRoute, (HttpContext _) => throw new InvalidOperationException("probe backend exploded")).AllowAnonymous();
        Func<int, Task> rejectBody = status => Task.FromException(new BadHttpRequestException("probe rejected body", status));
        app.MapPost(RejectedBodyRouteTemplate, rejectBody).AllowAnonymous();
        app.MapGet(ThrottledRoute, (HttpContext http) =>
        {
            http.Response.Headers.RetryAfter = "7";
            return Result.Fail<Probe>(new Error(
                ErrorType.TooManyRequests,
                "device_assets.probe_throttled",
                "Probe requests are throttled.")).ToResponse(http);
        }).AllowAnonymous();
        app.MapGet(ProtectedRoute, () => Results.Ok(new ProtectedProbe("protected")));
        app.MapPost(ProtectedPostRoute, (ProbeRequest request) => Results.Ok(new ProtectedProbe(request.Name)));
        app.MapPost(DeclaredFailureRoute, (ProbeRequest request) => Results.Ok(new ProtectedProbe(request.Name)))
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status409Conflict);
        app.MapGet(DeclaredAnonymousRoute, () => Results.Ok(new ProtectedProbe("declared-anonymous")))
            .AllowAnonymous()
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
        app.MapGet(PasswordChangeAllowedRoute, () => Results.Ok(new ProtectedProbe("password-change-allowed")))
            .AllowDuringPasswordChange();
        app.MapGet(DefaultPolicyRoute, () => Results.Ok(new ProtectedProbe("default-policy")))
            .RequireAuthorization();
        app.MapGet(AnonymousRoute, () => Results.Ok(new ProtectedProbe("anonymous"))).AllowAnonymous();
        return app;
    }

    private static Probe Probe(Guid id) => new(
        id,
        "DEV-0001",
        ProbeState.Running,
        null,
        new DateOnly(2026, 3, 5),
        new TimeOnly(8, 30, 15, 500),
        new DateTimeOffset(2026, 3, 5, 8, 30, 15, 250, TimeSpan.FromHours(8)));
}

internal sealed record ProtectedProbe(string Scope);

internal sealed record ProbeRequest(string Name, ProbeState State, DateTimeOffset SampledAt);

/// <summary>
/// 测试请求体：字段齐全，避免绑定阶段失败掩盖被验证的契约。
/// </summary>
internal static class ProbePayloads
{
    internal const string Valid = """
        {"name":"DEV-0001","state":"idle","sampledAt":"2026-03-05T00:30:15.000Z"}
        """;

    internal const string WithUnknownField = """
        {"name":"DEV-0001","state":"idle","sampledAt":"2026-03-05T00:30:15.000Z","futureField":{"a":1}}
        """;

    internal static string WithName(string name) => $$"""
        {"name":"{{name}}","state":"idle","sampledAt":"2026-03-05T00:30:15.000Z"}
        """;
}

internal enum ProbeState
{
    [StableCode("idle")]
    Idle,

    /// <summary>
    /// 用与成员名不同的稳定代码，证明契约取显式声明而不是 C# 标识符。
    /// </summary>
    [StableCode("running")]
    Running,

    [StableCode("faulted")]
    Faulted,
}

internal sealed record Probe(
    Guid Id,
    string Code,
    ProbeState State,
    string? Note,
    DateOnly ProductionDay,
    TimeOnly ShiftStart,
    DateTimeOffset SampledAt);
