namespace BookIT.Application.DTOs.Customer;

public sealed record CustomerDTO(
    long Id,
    string Name,
    string PhoneNumber,
    int TotalBookings,
    int NoShows,
    DateOnly? LastVisit);

public sealed record PagedCustomersDTO(
    IReadOnlyList<CustomerDTO> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);

public sealed record UpdateCustomerDTO(string Name, string PhoneNumber);
