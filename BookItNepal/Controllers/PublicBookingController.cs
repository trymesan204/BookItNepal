using BookIT.Application.Abstractions.Repository;
using BookIT.Application.Abstractions.Services;
using BookIT.Application.DTOs.Booking;
using BookIT.Domain.Entities;
using BookIT.Domain.Enums;
using BookIT.Persistence.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;

namespace BookItNepal.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/{orgSlug}/bookings")]
public sealed partial class PublicBookingController(
    BookItDbContext dbContext,
    IOrganizationRepository organizationRepository,
    IBookingService bookingService) : ControllerBase
{
    private const int SlotStepMinutes = 15;
    private static readonly TimeZoneInfo KathmanduTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kathmandu");

    [HttpPost]
    public async Task<IActionResult> Post(
        [FromRoute] string orgSlug,
        PublicBookingCreateRequest request,
        CancellationToken cancellationToken)
    {
        if (request.ServiceId <= 0 || request.StartTime < 0 || request.StartTime >= 24 * 60 || request.Date == default)
        {
            return BadRequest(new { message = "A valid service, date and start time are required." });
        }

        var organizationId = await ResolveOrganizationIdAsync(orgSlug, cancellationToken);
        if (organizationId is null)
        {
            return NotFound();
        }

        var customerName = request.Name?.Trim();
        var normalizedPhone = NormalizePhoneNumber(request.PhoneNumber);
        var email = request.Email?.Trim();
        if (string.IsNullOrWhiteSpace(customerName) || string.IsNullOrWhiteSpace(normalizedPhone))
        {
            return BadRequest(new { message = "A customer name and phone number are required." });
        }

        var service = await dbContext.Services.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == request.ServiceId && item.OrganizationId == organizationId.Value && item.IsActive, cancellationToken);

        if (service is null)
        {
            return NotFound();
        }

        var staffAssignment = await GetAssignedStaffAsync(
            organizationId.Value,
            service,
            request.Date,
            request.StartTime,
            request.StaffId,
            cancellationToken);

        if (staffAssignment.IsInvalidSelection)
        {
            return NotFound();
        }

        if (staffAssignment.StaffId is null)
        {
            return Conflict(new { message = "That slot was just taken, please pick another." });
        }

        try
        {
            using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

            var customer = await UpsertCustomerAsync(organizationId.Value, customerName, normalizedPhone, email, cancellationToken);
            var booking = new Booking
            {
                OrganizationId = organizationId.Value,
                CustomerId = customer.Id,
                ServiceId = service.Id,
                StaffId = staffAssignment.StaffId!.Value,
                BookingDate = request.Date,
                StartTimeMinutes = request.StartTime,
                EndTimeMinutes = request.StartTime + service.DurationInMinutes,
                PriceAtBooking = service.Price,
                Status = BookingStatus.Pending,
                PublicToken = Guid.NewGuid()
            };

            await dbContext.Bookings.AddAsync(booking, cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            var staffName = await dbContext.Staff.AsNoTracking()
                .Where(item => item.Id == booking.StaffId)
                .Select(item => item.Name)
                .SingleAsync(cancellationToken);

            return Ok(new PublicBookingResponseDTO(
                booking.Id,
                booking.ServiceId,
                booking.BookingDate,
                booking.StartTimeMinutes,
                booking.EndTimeMinutes,
                booking.PriceAtBooking,
                booking.Status,
                booking.PublicToken,
                staffName,
                customer.Name,
                customer.PhoneNumber));
        }
        catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("23P01", StringComparison.Ordinal) == true)
        {
            return Conflict(new { message = "That slot was just taken, please pick another." });
        }
    }

    [HttpGet("token/{publicToken:guid}")]
    [HttpGet("{publicToken:guid}")]
    public async Task<IActionResult> Get(Guid publicToken, CancellationToken cancellationToken)
    {
        try
        {
            var booking = await bookingService.GetBookingByPublicTokenAsync(publicToken, cancellationToken);
            return booking is null ? NotFound() : Ok(booking);
        }
        catch (UnauthorizedAccessException)
        {
            return NotFound();
        }
        catch
        {
            return Problem("Unable to retrieve the booking.");
        }
    }

    [HttpPut("token/{publicToken:guid}/cancel")]
    [HttpPut("{publicToken:guid}/cancel")]
    public async Task<IActionResult> Put(Guid publicToken, CancellationToken cancellationToken)
    {
        try
        {
            var booking = await bookingService.GetBookingByPublicTokenAsync(publicToken, cancellationToken);
            if (booking is null)
            {
                return NotFound();
            }

            var nowInKathmandu = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, KathmanduTimeZone);
            var startLocal = booking.BookingDate.ToDateTime(TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(booking.StartTimeMinutes)), DateTimeKind.Unspecified);
            var startInKathmandu = TimeZoneInfo.ConvertTime(new DateTimeOffset(startLocal, TimeSpan.FromHours(5.75)), KathmanduTimeZone).DateTime;
            var canCancel = startInKathmandu - nowInKathmandu > TimeSpan.FromHours(1);

            if (!canCancel)
            {
                return Conflict(new { message = "Bookings can only be cancelled more than one hour before the start time." });
            }

            var cancelled = await bookingService.CancelPublicBookingAsync(publicToken, cancellationToken);
            return cancelled ? NoContent() : NotFound();
        }
        catch (UnauthorizedAccessException)
        {
            return NotFound();
        }
        catch
        {
            return Problem("Unable to cancel the booking.");
        }
    }

    private async Task<long?> ResolveOrganizationIdAsync(string orgSlug, CancellationToken cancellationToken)
    {
        var organization = await organizationRepository.GetBySlugAsync(orgSlug, cancellationToken);
        return organization?.Id;
    }

    private async Task<StaffSelectionResult> GetAssignedStaffAsync(
        long organizationId,
        BookIT.Domain.Entities.Service service,
        DateOnly bookingDate,
        int startTime,
        long? requestedStaffId,
        CancellationToken cancellationToken)
    {
        var staffQuery = dbContext.Staff.AsNoTracking()
            .Where(item => item.OrganizationId == organizationId && item.IsActive && item.IsBookable);

        if (requestedStaffId.HasValue)
        {
            var specificStaff = await staffQuery
                .SingleOrDefaultAsync(item => item.Id == requestedStaffId.Value, cancellationToken);

            if (specificStaff is null)
            {
                return new StaffSelectionResult(null, true);
            }

            var isAvailable = await IsStaffSlotAvailable(organizationId, specificStaff.Id, bookingDate, startTime, service.DurationInMinutes, cancellationToken);
            return new StaffSelectionResult(isAvailable ? specificStaff.Id : null, false);
        }

        var candidateStaff = await staffQuery
            .Select(item => new
            {
                item.Id,
                BookingCount = item.Bookings.Count(booking =>
                    booking.BookingDate == bookingDate &&
                    booking.Status != BookingStatus.Cancelled &&
                    booking.Status != BookingStatus.NoShow)
            })
            .OrderBy(item => item.BookingCount)
            .ThenBy(item => item.Id)
            .ToListAsync(cancellationToken);

        foreach (var staffMember in candidateStaff)
        {
            var isAvailable = await IsStaffSlotAvailable(organizationId, staffMember.Id, bookingDate, startTime, service.DurationInMinutes, cancellationToken);
            if (isAvailable)
            {
                return new StaffSelectionResult(staffMember.Id, false);
            }
        }

        return new StaffSelectionResult(null, false);
    }

    private async Task<bool> IsStaffSlotAvailable(
        long organizationId,
        long staffId,
        DateOnly bookingDate,
        int startTimeMinutes,
        int serviceDuration,
        CancellationToken cancellationToken)
    {
        var endTimeMinutes = startTimeMinutes + serviceDuration;
        var workingHour = await dbContext.WorkingHours.AsNoTracking()
            .SingleOrDefaultAsync(item => item.OrganizationId == organizationId && item.DayOfWeek == (int)bookingDate.DayOfWeek, cancellationToken);

        if (workingHour is null)
        {
            return false;
        }

        if (startTimeMinutes < workingHour.OpeningHourMinutes || endTimeMinutes > workingHour.ClosingHourMinutes)
        {
            return false;
        }

        var nowLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, KathmanduTimeZone);
        if (bookingDate == DateOnly.FromDateTime(nowLocal.Date) && startTimeMinutes < nowLocal.Hour * 60 + nowLocal.Minute)
        {
            return false;
        }

        return !await dbContext.Bookings.AsNoTracking()
            .AnyAsync(item =>
                item.OrganizationId == organizationId &&
                item.StaffId == staffId &&
                item.BookingDate == bookingDate &&
                item.Status != BookingStatus.Cancelled &&
                item.Status != BookingStatus.NoShow &&
                item.StartTimeMinutes < endTimeMinutes &&
                item.EndTimeMinutes > startTimeMinutes,
                cancellationToken);
    }

    private async Task<Customer> UpsertCustomerAsync(
        long organizationId,
        string customerName,
        string normalizedPhone,
        string? email,
        CancellationToken cancellationToken)
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync($@"
            INSERT INTO customers (organization_id, name, phone_number, email)
            VALUES ({organizationId}, {customerName}, {normalizedPhone}, {email})
            ON CONFLICT (organization_id, phone_number)
            DO UPDATE SET name = EXCLUDED.name, email = EXCLUDED.email;");

        return await dbContext.Customers.SingleAsync(item => item.OrganizationId == organizationId && item.PhoneNumber == normalizedPhone, cancellationToken);
    }

    private sealed record StaffSelectionResult(long? StaffId, bool IsInvalidSelection);

    private static string NormalizePhoneNumber(string? phoneNumber)
    {
        if (string.IsNullOrWhiteSpace(phoneNumber))
        {
            return string.Empty;
        }

        var digits = Regex.Replace(phoneNumber, "[^0-9]", string.Empty);
        if (digits.Length <= 0)
        {
            return string.Empty;
        }

        return digits.StartsWith("0")
            ? "+977" + digits.TrimStart('0')
            : "+" + digits;
    }
}

