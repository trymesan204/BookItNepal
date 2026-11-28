using BookIT.Application.Abstractions.Repository;
using BookIT.Domain.Enums;
using BookIT.Persistence.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookItNepal.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/{orgSlug}")]
public sealed class PublicAvailabilityController(
    BookItDbContext dbContext,
    IOrganizationRepository organizationRepository) : ControllerBase
{
    private const int SlotStepMinutes = 15;
    private static readonly TimeZoneInfo KathmanduTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kathmandu");

    [HttpGet("availability")]
    public async Task<IActionResult> GetAvailability(
        [FromRoute] string orgSlug,
        [FromQuery] long serviceId,
        [FromQuery] DateOnly date,
        [FromQuery] long? staffId,
        CancellationToken cancellationToken)
    {
        if (serviceId <= 0 || date == default)
        {
            return BadRequest(new { message = "serviceId and date are required." });
        }

        var organizationId = await ResolveOrganizationIdAsync(orgSlug, cancellationToken);
        if (organizationId is null)
        {
            return NotFound();
        }

        var service = await dbContext.Services.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == serviceId && item.OrganizationId == organizationId.Value && item.IsActive, cancellationToken);

        if (service is null)
        {
            return NotFound();
        }

        if (staffId.HasValue)
        {
            var member = await dbContext.Staff.AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == staffId.Value && item.OrganizationId == organizationId.Value && item.IsActive && item.IsBookable, cancellationToken);

            if (member is null)
            {
                return NotFound();
            }
        }

        var availableStarts = await GetAvailableStartsAsync(organizationId.Value, service, date, staffId, cancellationToken);
        return Ok(availableStarts);
    }

    private async Task<long?> ResolveOrganizationIdAsync(string orgSlug, CancellationToken cancellationToken)
    {
        var organization = await organizationRepository.GetBySlugAsync(orgSlug, cancellationToken);
        return organization?.Id;
    }

    private async Task<List<int>> GetAvailableStartsAsync(
        long organizationId,
        BookIT.Domain.Entities.Service service,
        DateOnly date,
        long? staffId,
        CancellationToken cancellationToken)
    {
        var workingHour = await dbContext.WorkingHours.AsNoTracking()
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.DayOfWeek == (int)date.DayOfWeek, cancellationToken);

        if (workingHour is null)
        {
            return [];
        }

        var candidateStaffIds = staffId.HasValue
            ? await dbContext.Staff.AsNoTracking()
                .Where(item => item.Id == staffId.Value && item.OrganizationId == organizationId && item.IsActive && item.IsBookable)
                .Select(item => item.Id)
                .ToListAsync(cancellationToken)
            : await dbContext.Staff.AsNoTracking()
                .Where(item => item.OrganizationId == organizationId && item.IsActive && item.IsBookable)
                .OrderBy(item => item.Bookings.Count(booking => booking.BookingDate == date && booking.Status != BookingStatus.Cancelled && booking.Status != BookingStatus.NoShow))
                .ThenBy(item => item.Id)
                .Select(item => item.Id)
                .ToListAsync(cancellationToken);

        var availableStarts = new HashSet<int>();
        var nowLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, KathmanduTimeZone);
        var currentMinuteOfDay = nowLocal.Hour * 60 + nowLocal.Minute;

        foreach (var candidateStaffId in candidateStaffIds)
        {
            for (var candidateStart = workingHour.OpeningHourMinutes; candidateStart + service.DurationInMinutes <= workingHour.ClosingHourMinutes; candidateStart += SlotStepMinutes)
            {
                if (date == DateOnly.FromDateTime(nowLocal.Date) && candidateStart < currentMinuteOfDay)
                {
                    continue;
                }

                var candidateEnd = candidateStart + service.DurationInMinutes;
                var overlaps = await dbContext.Bookings.AsNoTracking()
                    .AnyAsync(item =>
                        item.OrganizationId == organizationId &&
                        item.StaffId == candidateStaffId &&
                        item.BookingDate == date &&
                        item.Status != BookingStatus.Cancelled &&
                        item.Status != BookingStatus.NoShow &&
                        item.StartTimeMinutes < candidateEnd &&
                        item.EndTimeMinutes > candidateStart,
                        cancellationToken);

                if (!overlaps)
                {
                    availableStarts.Add(candidateStart);
                }
            }
        }

        return availableStarts.OrderBy(start => start).ToList();
    }
}
