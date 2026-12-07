using Clinic.Application.Common;
using Clinic.Application.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Clinic.Application.Features.Admin.Commands.RetryOutboxMessage;

public class RetryOutboxMessageCommandHandler : IRequestHandler<RetryOutboxMessageCommand, Result<bool>>
{
    private readonly IApplicationDbContext _context;

    public RetryOutboxMessageCommandHandler(IApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<Result<bool>> Handle(RetryOutboxMessageCommand request, CancellationToken cancellationToken)
    {
        var msg = await _context.OutboxMessages
            .FirstOrDefaultAsync(m => m.Id == request.Id, cancellationToken);

        if (msg is null)
            return Result<bool>.Failure(AppMessages.OutboxMessageNotFound, ErrorType.NotFound);

        msg.Attempts = 0;
        msg.Error = null;
        msg.ProcessedOnUtc = null;
        await _context.SaveChangesAsync(cancellationToken);

        return Result<bool>.Success(true);
    }
}
