using System.Security.Claims;
using Accord.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Accord.Api.Core.Services;

public class DemoAuthorization(DemoDbContext db)
{
    public const string PartnerGroup = "partners";

    public virtual async Task<Dictionary<Guid, short>> LoadGrantsAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (!user.IsInRole("FederatedPartner")) return [];
        return await db.NodeGroupPermissions.AsNoTracking()
            .Where(permission => permission.GroupKey == PartnerGroup)
            .ToDictionaryAsync(permission => permission.NodeId, permission => permission.AccessLevel, cancellationToken);
    }

    public virtual short PermissionFor(ClaimsPrincipal user, Guid nodeId, IReadOnlyDictionary<Guid, short> grants)
    {
        if (user.IsInRole("SystemAdmin")) return 4;
        if (user.IsInRole("IncidentAdmin") || user.IsInRole("ServiceDesk")) return 2;
        return user.IsInRole("FederatedPartner") && grants.TryGetValue(nodeId, out var access) ? access : (short)0;
    }

    public virtual string AccessName(short access) => access switch
    {
        1 => "Reference",
        2 => "Read",
        3 => "Write",
        4 => "Owner",
        _ => throw new ArgumentOutOfRangeException(nameof(access))
    };
}
