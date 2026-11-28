using BookIT.Domain.Enums;

namespace BookIT.Application.DTOs.Booking;

public sealed record PublicBookingCreateRequest(
    long ServiceId,
    DateOnly Date,
    int StartTime,
    long? StaffId,
    string Name,
    string PhoneNumber,
    string? Email = null);

public sealed record PublicBookingResponseDTO(
    long Id,
    long ServiceId,
    DateOnly BookingDate,
    int StartTimeMinutes,
    int EndTimeMinutes,
    decimal PriceAtBooking,
    BookingStatus Status,
    Guid PublicToken,
    string StaffName,
    string CustomerName,
    string CustomerPhone);
