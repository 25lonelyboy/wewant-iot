using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using WeWant.Iot.Framework.Http.Problems;
using WeWant.Iot.Framework.Http.RequestContext;

namespace WeWant.Iot.Framework.Http.OpenApi;

/// <summary>
/// OpenAPI 共享约定（ADR-0024、ADR-0028）：文档名、operationId、可选 traceparent 头、健康检查路径、
/// 通用 bearerAuth 安全方案、默认 Bearer 要求与显式匿名，以及 ProblemDetails、分页信封与 201/202/204 组件；
/// ProblemDetails schema、共享失败响应组件与描述从 <see cref="ProblemContract"/> 闭合声明表派生，
/// 逐操作失败响应按操作结构派生并与端点声明合并，端点不重复声明描述或 schema。
/// </summary>
internal static class PlatformOpenApi
{
    internal const string DocumentName = "v1";
    internal const string HealthTag = "health";
    internal const string BearerSchemeName = "bearerAuth";
    internal const string ProblemContentType = "application/problem+json";

    private static readonly int[] AllOperationFailureStatuses =
    [
        StatusCodes.Status405MethodNotAllowed,
        StatusCodes.Status500InternalServerError,
    ];

    private static readonly int[] AuthenticatedOperationFailureStatuses =
    [
        StatusCodes.Status401Unauthorized,
        StatusCodes.Status403Forbidden,
    ];

    private static readonly int[] RequestBodyFailureStatuses =
    [
        StatusCodes.Status413PayloadTooLarge,
        StatusCodes.Status415UnsupportedMediaType,
    ];

    internal static void Configure(OpenApiOptions options)
    {
        options.AddDocumentTransformer<PlatformOpenApiDocumentTransformer>();
        options.AddOperationTransformer<PlatformOpenApiOperationTransformer>();
        options.AddSchemaTransformer<PlatformOpenApiSchemaTransformer>();
    }

    /// <summary>
    /// 由 HTTP 方法与路由模板生成稳定 operationId；路由约束、分隔符与非字母数字字符不参与命名，
    /// 因此控制器或处理方法重命名不会改变调用面。
    /// </summary>
    internal static string BuildOperationId(string method, string route)
    {
        var operationId = new StringBuilder(method.ToLowerInvariant());
        foreach (var segment in route.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            var name = segment.Trim('{', '}');
            var constraint = name.IndexOf(':');
            if (constraint >= 0)
            {
                name = name[..constraint];
            }

            foreach (var part in name.Split(['-', '.', '_'], StringSplitOptions.RemoveEmptyEntries))
            {
                var identifier = new string(part.Where(char.IsLetterOrDigit).ToArray());
                if (identifier.Length == 0)
                {
                    continue;
                }

                operationId.Append(char.ToUpperInvariant(identifier[0])).Append(identifier.AsSpan(1));
            }
        }

        return operationId.ToString();
    }

    /// <summary>
    /// 每个操作共用的约定：稳定 operationId 与可选入站 traceparent 头。
    /// </summary>
    internal static void ApplyOperationConventions(OpenApiOperation operation, string method, string route)
    {
        operation.OperationId = BuildOperationId(method, route);
        operation.Parameters ??= new List<IOpenApiParameter>();
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = RequestTrace.TraceParentHeader,
            In = ParameterLocation.Header,
            Required = false,
            Description = "W3C Trace Context of the caller. Invalid values are ignored; server-side tracing supplies the trace id when absent.",
            Schema = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Pattern = "^[0-9a-f]{2}-[0-9a-f]{32}-[0-9a-f]{16}-[0-9a-f]{2}$",
            },
        });
    }

    internal static bool AddHealthPath(
        OpenApiDocument document,
        IReadOnlySet<string> mappedPaths,
        string path,
        string summary,
        string description,
        bool reportsUnhealthy)
    {
        document.Paths ??= new OpenApiPaths();
        if (!mappedPaths.Contains(path) || document.Paths.ContainsKey(path))
        {
            return false;
        }

        var responses = new OpenApiResponses
        {
            ["200"] = TextResponse("Healthy", "The probe reports healthy."),
        };
        if (reportsUnhealthy)
        {
            responses["503"] = TextResponse("Unhealthy", "The probe reports unhealthy.");
        }

        var operation = new OpenApiOperation
        {
            Tags = new HashSet<OpenApiTagReference> { new(HealthTag, document) },
            Summary = summary,
            Description = description,
            Responses = responses,
            Security = [],
        };
        ApplyOperationConventions(operation, HttpMethod.Get.Method, path);
        ApplyFailureResponseReferences(
            operation,
            StructuralFailureStatuses(isAnonymous: true, hasRequestBody: false),
            document);
        document.Paths[path] = new OpenApiPathItem
        {
            Operations = new Dictionary<HttpMethod, OpenApiOperation> { [HttpMethod.Get] = operation },
        };
        return true;
    }

    /// <summary>
    /// operationId 必须是文档内唯一的字符串；冲突时构建期导出直接失败，而不是产出下游无法消费的文档。
    /// </summary>
    internal static void EnsureUniqueOperationIds(OpenApiDocument document)
    {
        var duplicates = (document.Paths ?? new OpenApiPaths())
            .SelectMany(path => path.Value.Operations?.Values ?? Enumerable.Empty<OpenApiOperation>())
            .Select(operation => operation.OperationId)
            .OfType<string>()
            .GroupBy(operationId => operationId, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToArray();

        if (duplicates.Length > 0)
        {
            throw new InvalidOperationException(
                $"OpenAPI operationId 冲突：{string.Join(", ", duplicates)}。调整路由命名或扩展 operationId 生成约定。");
        }
    }

    /// <summary>
    /// 受保护与匿名端点的文档标注：显式匿名写空 security 列表，其余按默认策略要求 bearerAuth。
    /// </summary>
    internal static void ApplyOperationSecurity(OpenApiOperation operation, IList<object> endpointMetadata, OpenApiDocument document)
    {
        if (IsAnonymous(endpointMetadata))
        {
            operation.Security = [];
            return;
        }

        operation.Security =
        [
            new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference(BearerSchemeName, document)] = [],
            },
        ];
    }

    /// <summary>
    /// 逐操作失败响应：结构派生 405/500 全挂、401/403 仅非匿名、413/415 仅带请求体，再与端点声明的状态合并去重；
    /// 每个状态只出现一次且引用共享失败响应组件。
    /// </summary>
    internal static void ApplyFailureResponses(
        OpenApiOperation operation,
        IList<object> endpointMetadata,
        string method,
        string route,
        OpenApiDocument document)
    {
        var isAnonymous = IsAnonymous(endpointMetadata);
        var hasRequestBody = endpointMetadata.OfType<IAcceptsMetadata>().Any();
        var statuses = new SortedSet<int>(StructuralFailureStatuses(isAnonymous, hasRequestBody));
        foreach (var status in DeclaredProblemStatuses(endpointMetadata, method, route))
        {
            statuses.Add(status);
        }

        ApplyFailureResponseReferences(operation, statuses, document);
    }

    private static bool IsAnonymous(IList<object> endpointMetadata) =>
        endpointMetadata.OfType<IAllowAnonymous>().Any();

    private static IEnumerable<int> StructuralFailureStatuses(bool isAnonymous, bool hasRequestBody)
    {
        foreach (var status in AllOperationFailureStatuses)
        {
            yield return status;
        }

        if (!isAnonymous)
        {
            foreach (var status in AuthenticatedOperationFailureStatuses)
            {
                yield return status;
            }
        }

        if (hasRequestBody)
        {
            foreach (var status in RequestBodyFailureStatuses)
            {
                yield return status;
            }
        }
    }

    private static IEnumerable<int> DeclaredProblemStatuses(
        IList<object> endpointMetadata,
        string method,
        string route)
    {
        foreach (var metadata in endpointMetadata.OfType<IProducesResponseTypeMetadata>())
        {
            if (!metadata.ContentTypes.Any(
                contentType => string.Equals(contentType, ProblemContentType, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var statusCode = metadata.StatusCode;
            if (!ProblemContract.IsDeclaredStatus(statusCode))
            {
                throw new InvalidOperationException(
                    $"端点 {method} /{route.TrimStart('/')} 声明的 Problem 失败状态 {statusCode} 未登记在 Problem 闭合声明表中，无法生成 OpenAPI 文档。");
            }

            yield return statusCode;
        }
    }

    private static void ApplyFailureResponseReferences(
        OpenApiOperation operation,
        IEnumerable<int> statuses,
        OpenApiDocument document)
    {
        operation.Responses ??= new OpenApiResponses();
        foreach (var status in statuses)
        {
            if (!ProblemContract.IsDeclaredStatus(status))
            {
                throw new InvalidOperationException(
                    $"失败状态 {status} 未登记在 Problem 闭合声明表中，无法生成 OpenAPI 文档。");
            }

            var key = StatusKey(status);
            operation.Responses[key] = new OpenApiResponseReference(key, document);
        }
    }

    /// <summary>
    /// 一次声明所有端点共用的形状组件：ProblemDetails 扩展成员、bearerAuth 安全方案、
    /// 分页信封与成功状态码；端点不重复声明，客户端生成只需消费这些组件。
    /// </summary>
    internal static void AddSharedComponents(OpenApiDocument document, ProblemCodeRegistry problemCodes)
    {
        document.Components ??= new OpenApiComponents();
        var components = document.Components;
        components.Schemas ??= new Dictionary<string, IOpenApiSchema>();
        components.Responses ??= new Dictionary<string, IOpenApiResponse>();
        components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();

        components.Schemas["ProblemDetails"] = ProblemDetailsSchema(problemCodes);
        components.SecuritySchemes.TryAdd(BearerSchemeName, new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "Access token sent as Authorization: Bearer <token>.",
        });
        // 同一状态有多行（错误语义行与协议级失败行）时，组件描述按声明表行序以单个空格连接，不另写副本。
        foreach (var rows in ProblemContract.Declarations.GroupBy(declaration => declaration.StatusCode))
        {
            var status = rows.Key.ToString(CultureInfo.InvariantCulture);
            var description = string.Join(" ", rows.Select(row => row.OpenApiDescription));
            var response = ProblemResponse(document, description);
            if (rows.Key == StatusCodes.Status429TooManyRequests)
            {
                response.Headers = new Dictionary<string, IOpenApiHeader>
                {
                    ["Retry-After"] = new OpenApiHeader
                    {
                        Description = "Seconds to wait before retrying, or an HTTP-date.",
                        Required = true,
                        Schema = new OpenApiSchema { Type = JsonSchemaType.String },
                    },
                };
            }

            components.Responses[status] = response;
        }

        components.Schemas.TryAdd("Page", PageSchema());
        components.Responses.TryAdd("201", CreatedResponse());
        components.Responses.TryAdd("202", new OpenApiResponse
        {
            Description = "Request accepted for asynchronous processing; the result is not in the response body.",
        });
        components.Responses.TryAdd("204", new OpenApiResponse
        {
            Description = "Operation completed without a response body.",
        });
    }

    private static string StatusKey(int statusCode) =>
        statusCode.ToString(CultureInfo.InvariantCulture);

    private static OpenApiResponse TextResponse(string example, string description) => new()
    {
        Description = description,
        Content = new Dictionary<string, OpenApiMediaType>
        {
            ["text/plain"] = new()
            {
                Schema = new OpenApiSchema { Type = JsonSchemaType.String },
                Example = JsonValue.Create(example),
            },
        },
    };

    private static OpenApiResponse ProblemResponse(OpenApiDocument document, string description) => new()
    {
        Description = description,
        Content = new Dictionary<string, OpenApiMediaType>
        {
            [ProblemContentType] = new()
            {
                Schema = new OpenApiSchemaReference("ProblemDetails", document),
            },
        },
    };

    private static OpenApiResponse CreatedResponse() => new()
    {
        Description = "Resource created; the Location header identifies the new resource.",
        Headers = new Dictionary<string, IOpenApiHeader>
        {
            ["Location"] = new OpenApiHeader
            {
                Description = "Absolute or relative URI of the created resource.",
                Required = true,
                Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uri" },
            },
        },
        Content = new Dictionary<string, OpenApiMediaType>
        {
            ["application/json"] = new() { Schema = new OpenApiSchema() },
        },
    };

    private static OpenApiSchema ProblemDetailsSchema(ProblemCodeRegistry problemCodes)
    {
        var properties = new Dictionary<string, IOpenApiSchema>
        {
            ["type"] = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uri" },
            [ProblemContract.TitleMember] = new OpenApiSchema { Type = JsonSchemaType.String },
            [ProblemContract.StatusMember] = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32" },
            ["detail"] = new OpenApiSchema { Type = JsonSchemaType.String },
            ["instance"] = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uri" },
        };
        foreach (var member in ProblemContract.ExtensionMembers)
        {
            properties[member] = ProblemExtensionSchema(member, problemCodes);
        }

        return new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            Description = ProblemContract.SchemaDescription,
            Properties = properties,
            Required = new HashSet<string>(ProblemContract.RequiredMembers, StringComparer.Ordinal),
        };
    }

    private static IOpenApiSchema ProblemExtensionSchema(string member, ProblemCodeRegistry problemCodes) => member switch
    {
        ProblemContract.CodeMember => new OpenApiSchema
        {
            Type = JsonSchemaType.String,
            Description = ProblemContract.CodeDescription,
            Enum = problemCodes.Codes.Select(code => (JsonNode)JsonValue.Create(code.Value)!).ToList(),
        },
        ProblemContract.TraceIdMember => new OpenApiSchema
        {
            Type = JsonSchemaType.String,
            Pattern = ProblemContract.TraceIdPattern,
            Description = ProblemContract.TraceIdDescription,
        },
        ProblemContract.ErrorsMember => new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            Description = ProblemContract.ErrorsDescription,
            AdditionalProperties = new OpenApiSchema
            {
                Type = JsonSchemaType.Array,
                Items = new OpenApiSchema { Type = JsonSchemaType.String },
            },
        },
        _ => throw new InvalidOperationException($"Problem wire 成员 {member} 没有 OpenAPI schema 声明。"),
    };

    private static OpenApiSchema PageSchema() => new()
    {
        Type = JsonSchemaType.Object,
        Description = "Offset pagination envelope: page starts at 1, pageSize defaults to 50 and is capped at 200, "
            + "and every sort has a stable id tiebreaker.",
        Properties = new Dictionary<string, IOpenApiSchema>
        {
            ["items"] = new OpenApiSchema
            {
                Type = JsonSchemaType.Array,
                Items = new OpenApiSchema(),
                Description = "Page items; the item shape is defined by the endpoint.",
            },
            ["page"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32", Minimum = "1", Default = JsonValue.Create(1) },
            ["pageSize"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32", Maximum = "200", Default = JsonValue.Create(50) },
            ["total"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int64", Description = "Total number of matching items." },
        },
        Required = new HashSet<string> { "items", "page", "pageSize", "total" },
    };
}
