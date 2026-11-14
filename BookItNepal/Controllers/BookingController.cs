using BookIT.Application.Abstractions.Services;
using BookIT.Application.DTOs.Booking;
using BookIT.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace BookItNepal.Controllers;

[ApiController]
[Authorize]
[Route("api/bookings")]
public sealed class BookingController(IBookingService bookingService) : ControllerBase
{
    [Authorize(Roles = "Admin,Manager")]
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        try
        {
            var bookings = await bookingService.GetBookingsByOrganizationAsync(cancellationToken);
            return Ok(bookings);
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized();
        }
        catch
        {
            return Problem("Unable to retrieve bookings.");
        }
    }

    [HttpGet("mine")]
    public async Task<IActionResult> GetMine(CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId)) return Unauthorized();
        try
        {
            var bookings = await bookingService.GetBookingsByStaffAsync(userId, cancellationToken);
            return Ok(bookings);
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized();
        }
    }

    [Authorize(Roles = "Admin,Manager")]
    [HttpGet("{bookingId:long}")]
    public async Task<IActionResult> GetByBookingId(long bookingId, CancellationToken cancellationToken)
    {
        try
        {
            var booking = await bookingService.GetBookingByOrganizationAndBookingIdAsync(bookingId, cancellationToken);
            return booking is null ? NotFound() : Ok(booking);
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized();
        }
        catch
        {
            return Problem("Unable to retrieve the booking.");
        }
    }

    [Authorize(Roles = "Admin,Manager")]
    [HttpGet("staff/{staffId:long}")]
    public async Task<IActionResult> GetByStaffId(long staffId, CancellationToken cancellationToken)
    {
        try
        {
            var bookings = await bookingService.GetBookingsByStaffAsync(staffId, cancellationToken);
            return Ok(bookings);
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized();
        }
        catch
        {
            return Problem("Unable to retrieve bookings for the staff member.");
        }
    }

    [Authorize(Roles = "Admin,Manager")]
    [HttpGet("customer/{customerId:long}")]
    public async Task<IActionResult> GetByCustomerId(long customerId, CancellationToken cancellationToken)
    {
        try
        {
            var bookings = await bookingService.GetBookingsByCustomerAsync(customerId, cancellationToken);
            return Ok(bookings);
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized();
        }
        catch
        {
            return Problem("Unable to retrieve bookings for the customer.");
        }
    }

    [Authorize(Roles = "Admin,Manager")]
    [HttpGet("service/{serviceId:long}")]
    public async Task<IActionResult> GetByServiceId(long serviceId, CancellationToken cancellationToken)
    {
        try
        {
            var bookings = await bookingService.GetBookingsByServiceAsync(serviceId, cancellationToken);
            return Ok(bookings);
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized();
        }
        catch
        {
            return Problem("Unable to retrieve bookings for the service.");
        }
    }

    [Authorize(Roles = "Admin,Manager")]
    [HttpPut("{bookingId:long}")]
    public async Task<IActionResult> Put(long bookingId, BookingDTO bookingDto, CancellationToken cancellationToken)
    {
        try
        {
            var updated = await bookingService.UpdateBookingAsync(bookingId, bookingDto, cancellationToken);
            return updated ? NoContent() : NotFound();
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized();
        }
        catch
        {
            return Problem("Unable to update the booking.");
        }

    }

    [HttpPut("{bookingId:long}/status")]
    public async Task<IActionResult> UpdateStatus(
        long bookingId,
        UpdateBookingStatusRequest request,
        CancellationToken cancellationToken)
    {
        var canManage = User.IsInRole("Admin") || User.IsInRole("Manager");
        var isStaff = User.IsInRole("Staff");
        var booking = await bookingService.GetBookingByOrganizationAndBookingIdAsync(bookingId, cancellationToken);
        if (booking is null) return NotFound();

        if (!canManage)
        {
            if (!isStaff || !TryGetUserId(out var userId) || booking.StaffId != userId)
                return Forbid();
            if (request.Status is not (BookingStatus.Completed or BookingStatus.NoShow))
                return Forbid();
        }

        var allowed = booking.Status switch
        {
            BookingStatus.Pending => request.Status is BookingStatus.Confirmed or BookingStatus.Cancelled or BookingStatus.Completed or BookingStatus.NoShow,
            BookingStatus.Confirmed => request.Status is BookingStatus.Cancelled or BookingStatus.Completed or BookingStatus.NoShow,
            _ => false
        };
        if (booking.Status == request.Status) return NoContent();
        if (!allowed) return Conflict(new { message = "This booking can no longer be moved to that status." });

        try
        {
            var updated = await bookingService.UpdateBookingStatusAsync(bookingId, request.Status, cancellationToken);
            return updated ? NoContent() : NotFound();
        }
        catch (UnauthorizedAccessException)
        {
            return Unauthorized();
        }
    }

    private bool TryGetUserId(out long userId)
    {
        var claim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? User.FindFirst("sub")?.Value;
        return long.TryParse(claim, out userId);
    }
}

public sealed record UpdateBookingStatusRequest(BookingStatus Status);
