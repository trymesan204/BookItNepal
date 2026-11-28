using BookIT.Domain.Enums;

namespace BookIT.Application.DTOs.Booking;

public sealed record BookingDTO(
	long Id,
	long CustomerId,
	long ServiceId,
	long StaffId,
	DateOnly BookingDate,
	int StartTimeMinutes,
	int EndTimeMinutes,
	decimal PriceAtBooking = 0m,
	BookingStatus Status = BookingStatus.Pending,
	Guid PublicToken = default,
	string CustomerName = "",
	string CustomerPhone = "",
	string ServiceName = "",
	string StaffName = "");
