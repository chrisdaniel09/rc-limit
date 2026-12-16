using MediatR;
using Microsoft.EntityFrameworkCore;
using RCLimit.BuildingBlocks.Contracts;
using RCLimit.BuildingBlocks.Domain.Paging;
using RCLimit.Modules.Identity.Contracts;
using RCLimit.Modules.Leads.Application.Abstractions;

namespace RCLimit.Modules.Leads.Application.Comments;

public record GetLeadCommentsQuery(Guid LeadId, PageQuery? Paging = null) : IRequest<PagedResult<LeadCommentDto>>;

public class GetLeadCommentsQueryHandler : IRequestHandler<GetLeadCommentsQuery, PagedResult<LeadCommentDto>>
{
    private readonly ILeadsDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IIdentityModuleApi _identity;

    public GetLeadCommentsQueryHandler(ILeadsDbContext db, ITenantContext tenant, IIdentityModuleApi identity)
    {
        _db = db;
        _tenant = tenant;
        _identity = identity;
    }

    public async Task<PagedResult<LeadCommentDto>> Handle(GetLeadCommentsQuery request, CancellationToken cancellationToken)
    {
        var paging = request.Paging ?? new PageQuery(1, 20);

        var query = _db.LeadComments
            .AsNoTracking()
            .Where(c => c.TenantId == _tenant.TenantId && c.LeadId == request.LeadId);

        var totalCount = await query.CountAsync(cancellationToken);

        var comments = await query
            .OrderByDescending(c => c.CreatedAt)
            .ThenByDescending(c => c.CommentId)
            .Skip(paging.Skip)
            .Take(paging.NormalizedPageSize)
            .ToListAsync(cancellationToken);

        var userIds = comments.Select(c => c.CreatedByUserId).Distinct().ToList();
        var userNames = new Dictionary<Guid, string>();

        foreach (var userId in userIds)
        {
            var user = await _identity.GetUserByIdAsync(userId, cancellationToken);
            if (user is not null)
                userNames[userId] = user.FullName ?? user.Email ?? userId.ToString();
        }

        var items = comments.Select(c => new LeadCommentDto(
            c.CommentId,
            c.CommentText,
            c.CreatedByUserId,
            userNames.TryGetValue(c.CreatedByUserId, out var userName) ? userName : null,
            c.CreatedAt
        )).ToList();

        return new PagedResult<LeadCommentDto>(items, paging.NormalizedPage, paging.NormalizedPageSize, totalCount);
    }
}
