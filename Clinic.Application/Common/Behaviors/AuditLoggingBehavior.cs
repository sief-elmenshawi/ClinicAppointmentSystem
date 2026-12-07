using Clinic.Application.Interfaces;
using Clinic.Domain.Entities;
using MediatR;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Clinic.Application.Common.Behaviors;

public class AuditLoggingBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    private readonly IApplicationDbContext _context;
    private readonly ICurrentUserService _currentUserService;

    private static readonly string[] SensitiveFieldNames =
    {
        "password", "token", "secret", "medicalhistory", "notes", "comment", "email", "phonenumber"
    };

    public AuditLoggingBehavior(IApplicationDbContext context, ICurrentUserService currentUserService)
    {
        _context = context;
        _currentUserService = currentUserService;
    }

    public async Task<TResponse> Handle(
        TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var requestName = typeof(TRequest).Name;
        var isCommand = requestName.EndsWith("Command");

        if (!isCommand)
            return await next(cancellationToken);

        var isSuccessful = true;

        try
        {
            var response = await next(cancellationToken);
            if (response is IResult result && !result.IsSuccess)
                isSuccessful = false;
            return response;
        }
        catch
        {
            isSuccessful = false;
            throw;
        }
        finally
        {
            // Clear tracked entities so failed entity state from the handler never poisons audit saving.
            _context.ChangeTracker.Clear();

            var log = new AuditLog
            {
                UserId = _currentUserService.UserId ?? "Anonymous",
                RequestName = requestName,
                RequestData = SerializeSafely(request),
                IsSuccessful = isSuccessful
            };

            _context.AuditLogs.Add(log);

            try
            {
                await _context.SaveChangesAsync(CancellationToken.None);
            }
            catch
            {
                // Audit logging must never break the primary request pipeline.
            }
        }
    }

    private const int MaxRequestDataLength = 4000;

    private static string SerializeSafely(TRequest request)
    {
        var jsonNode = JsonSerializer.SerializeToNode(request);
        RedactNode(jsonNode);
        var json = jsonNode?.ToJsonString() ?? string.Empty;
        return json.Length > MaxRequestDataLength ? json[..MaxRequestDataLength] : json;
    }

    private static void RedactNode(JsonNode? node)
    {
        if (node is JsonObject jsonObject)
        {
            foreach (var property in jsonObject.ToList())
            {
                if (SensitiveFieldNames.Any(sensitive =>
                        property.Key.Contains(sensitive, StringComparison.OrdinalIgnoreCase)))
                {
                    jsonObject[property.Key] = "***REDACTED***";
                }
                else
                {
                    RedactNode(property.Value);
                }
            }
        }
        else if (node is JsonArray jsonArray)
        {
            foreach (var item in jsonArray)
            {
                RedactNode(item);
            }
        }
    }
}
