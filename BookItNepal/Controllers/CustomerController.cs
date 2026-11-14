using BookIT.Application.Abstractions.Context;
using BookIT.Application.Abstractions.Services;
using BookIT.Application.DTOs.Booking;
using BookIT.Application.DTOs.Customer;
using BookIT.Domain.Enums;
using BookIT.Persistence.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;

namespace BookItNepal.Controllers;

[ApiController]
[Authorize(Roles = "Admin,Manager")]
[Route("api/customers")]
public sealed class CustomerController(
    BookItDbContext dbContext,
    IOrganizationContext organizationContext,
    IBookingService bookingService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedCustomersDTO>> Get(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        CancellationToken cancellationToken = default)
    {
        var organizationId = organizationContext.OrganizationId;
        if (organizationId is null) return Unauthorized();

        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var query = dbContext.Customers.AsNoTracking()
            .Where(customer => customer.OrganizationId == organizationId.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(customer =>
                EF.Functions.ILike(customer.Name, $"%{term}%") ||
                EF.Functions.ILike(customer.PhoneNumber, $"%{term}%"));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);
        var items = await query
            .OrderBy(customer => customer.Name)
            .ThenBy(customer => customer.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(customer => new CustomerDTO(
                customer.Id,
                customer.Name,
                customer.PhoneNumber,
                customer.Bookings.Count,
                customer.Bookings.Count(booking => booking.Status == BookingStatus.NoShow),
                customer.Bookings
                    .Where(booking => booking.Status == BookingStatus.Completed)
                    .Select(booking => (DateOnly?)booking.BookingDate)
                    .Max()))
            .ToListAsync(cancellationToken);

        return Ok(new PagedCustomersDTO(items, page, pageSize, totalCount, totalPages));
    }

    [HttpGet("{customerId:long}/bookings")]
    public async Task<ActionResult<List<BookingDTO>>> GetBookings(
        long customerId,
        CancellationToken cancellationToken)
    {
        var organizationId = organizationContext.OrganizationId;
        if (organizationId is null) return Unauthorized();
        var customerExists = await dbContext.Customers.AsNoTracking()
            .AnyAsync(customer => customer.Id == customerId && customer.OrganizationId == organizationId, cancellationToken);
        if (!customerExists) return NotFound();

        return Ok(await bookingService.GetBookingsByCustomerAsync(customerId, cancellationToken));
    }

    [HttpPut("{customerId:long}")]
    public async Task<IActionResult> Put(
        long customerId,
        UpdateCustomerDTO update,
        CancellationToken cancellationToken)
    {
        var organizationId = organizationContext.OrganizationId;
        if (organizationId is null) return Unauthorized();
        var name = update.Name.Trim();
        var phoneNumber = update.PhoneNumber.Trim();
        if (name.Length is 0 or > 200 ||
            !Regex.IsMatch(phoneNumber, @"^\+?[0-9][0-9\s()-]{6,19}$"))
        {
            return BadRequest(new { message = "Enter a valid name and phone number." });
        }

        var customer = await dbContext.Customers.SingleOrDefaultAsync(
            item => item.Id == customerId && item.OrganizationId == organizationId,
            cancellationToken);
        if (customer is null) return NotFound();

        var phoneInUse = await dbContext.Customers.AsNoTracking().AnyAsync(
            item => item.OrganizationId == organizationId && item.Id != customerId && item.PhoneNumber == phoneNumber,
            cancellationToken);
        if (phoneInUse) return Conflict(new { message = "That phone number belongs to another customer." });

        customer.Name = name;
        customer.PhoneNumber = phoneNumber;
        await dbContext.SaveChangesAsync(cancellationToken);
        return NoContent();
    }
}
