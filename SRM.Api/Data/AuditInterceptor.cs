using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SRM.Api.Models.Entities;
using SRM.Api.Models.Interfaces;
using SRM.Api.Utils.Extensions;
using System.Security.Claims;
using System.Text.Json;

namespace SRM.Api.Data
{
    public sealed class AuditInterceptor(IHttpContextAccessor http) : SaveChangesInterceptor
    {
        private static readonly HashSet<string> Ignored = ["PwdHash", "UpdatedAt"]; // nunca el hash de contraseña

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct = default)
        {
            if (eventData.Context is { } ctx)
            {
                var user = http.HttpContext?.User;
                var userId = user?.GetUserId();
                var origin = http.HttpContext?.Request.Path.Value;

                var entries = ctx.ChangeTracker.Entries()
                    .Where(e => e.Entity is IAuditable
                             && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
                    .ToList(); // ToList: abajo se agregan entidades al tracker

                foreach (var e in entries)
                {
                    var added = e.State == EntityState.Added;
                    var softDeleted = e.State == EntityState.Modified && e.Properties.Any(p =>
                        p.Metadata.Name == "IsDeleted" && p.IsModified && (bool)p.CurrentValue! && !(bool)p.OriginalValue!);

                    var changes = e.Properties
                        .Where(p => !Ignored.Contains(p.Metadata.Name) && (added ? p.CurrentValue != null : p.IsModified))
                        .ToDictionary(p => p.Metadata.Name, p => new { old = added ? null : p.OriginalValue, @new = p.CurrentValue });

                    ctx.Set<AuditLog>().Add(new AuditLog
                    {
                        Id = Guid.NewGuid(),
                        OccurredAt = DateTime.UtcNow,
                        UserId = userId,
                        UserEmail = user?.FindFirst(ClaimTypes.Email)?.Value,
                        Action = added ? "Created" : softDeleted || e.State == EntityState.Deleted ? "Deleted" : "Updated",
                        EntityType = e.Metadata.ClrType.Name,
                        EntityId = e.Property("Id").CurrentValue?.ToString() ?? "",
                        Changes = JsonSerializer.Serialize(changes),
                        Origin = origin
                    });
                }
            }
            return base.SavingChangesAsync(eventData, result, ct);
        }
    }
}
