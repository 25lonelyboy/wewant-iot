using Microsoft.AspNetCore.Authorization;
using WeWant.Iot.Kernel.Results;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication;

/// <summary>
/// 授权要求携带的拒绝原因：授权失败时 forbid 出口写出该 <see cref="Error"/>，
/// 未携带时回退授权拒绝兜底平台码；权限与数据范围要求实现该接口接入，不修改公共技术层。
/// </summary>
internal interface IErrorAuthorizationRequirement : IAuthorizationRequirement
{
    Error Error { get; }
}
