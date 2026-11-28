using BookIT.Application.Abstractions.Repository;
using BookIT.Application.Abstractions.Services;
using BookIT.Application.Abstractions.Context;
using BookIT.Application.DTOs.Staff;
using BookIT.Domain.Entities;

namespace BookIT.Application.Services;

public sealed class StaffService(
    IStaffRepository staffRepository,
    IPasswordHasher passwordHasher,
    IOrganizationContext organizationContext) : IStaffService
{
    public async Task<List<StaffDTO>> GetStaffByOrganizationAsync(CancellationToken cancellationToken)
    {
        var staff = await staffRepository.GetByOrganizationIdAsync(GetOrganizationId(), cancellationToken);
        return staff.Select(ToDTO).OrderByDescending(member => member.IsActive).ThenBy(member => member.IsBookable).ThenBy(member => member.Name).ToList();
    }

    public async Task<StaffDTO?> GetStaffByOrganizationAndStaffIdAsync(
        long staffId,
        CancellationToken cancellationToken)
    {
        var staff = await staffRepository.GetByOrganizationIdAndStaffIdAsync(GetOrganizationId(), staffId, cancellationToken);
        return staff is null ? null : ToDTO(staff);
    }

    public async Task<List<PublicStaffDTO>> GetPublicStaffAsync(
        CancellationToken cancellationToken)
    {
        var staff = await staffRepository.GetByOrganizationIdAsync(GetOrganizationId(), cancellationToken);
        return staff
            .Where(staffMember => staffMember.IsActive && staffMember.IsBookable)
            .Select(staffMember => new PublicStaffDTO(staffMember.Id, staffMember.Name))
            .ToList();
    }

    public async Task<StaffDTO> CreateStaffAsync(
        StaffDTO staffDto,
        CancellationToken cancellationToken)
    {
        var organizationId = GetOrganizationId();
        var normalizedPhoneNumber = staffDto.PhoneNumber.Trim();
        var existingStaff = await staffRepository.GetByOrganizationAndPhoneNumberAsync(
            normalizedPhoneNumber,
            organizationId,
            cancellationToken);

        if (existingStaff is not null)
        {
            throw new InvalidOperationException("A staff member with that phone number already exists in this organization.");
        }

        var staff = new Staff
        {
            Name = staffDto.Name,
            PhoneNumber = normalizedPhoneNumber,
            PasswordHash = passwordHasher.Hash(staffDto.Password),
            StaffType = staffDto.StaffType,
            IsBookable = staffDto.IsBookable,
            OrganizationId = organizationId
        };

        await staffRepository.AddAsync(staff, cancellationToken);
        await staffRepository.SaveChangesAsync(cancellationToken);
        return ToDTO(staff);
    }

    public async Task<bool> UpdateStaffAsync(
        long staffId,
        StaffDTO staffDto,
        CancellationToken cancellationToken)
    {
        var organizationId = GetOrganizationId();
        var staff = await staffRepository.GetByOrganizationIdAndStaffIdAsync(organizationId, staffId, cancellationToken);
        if (staff is null)
        {
            return false;
        }

        var normalizedPhoneNumber = staffDto.PhoneNumber.Trim();
        var duplicateStaff = await staffRepository.GetByOrganizationAndPhoneNumberAsync(
            normalizedPhoneNumber,
            organizationId,
            cancellationToken);

        if (duplicateStaff is not null && duplicateStaff.Id != staff.Id)
        {
            throw new InvalidOperationException("A staff member with that phone number already exists in this organization.");
        }

        staff.Name = staffDto.Name;
        staff.PhoneNumber = normalizedPhoneNumber;
        staff.StaffType = staffDto.StaffType;
        staff.IsBookable = staffDto.IsBookable;

        if (!string.IsNullOrWhiteSpace(staffDto.Password))
        {
            staff.PasswordHash = passwordHasher.Hash(staffDto.Password);
        }

        staffRepository.Update(staff);
        await staffRepository.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> DeleteStaffByOrganizationAsync(
        long staffId,
        CancellationToken cancellationToken)
    {
        var staff = await staffRepository.GetByOrganizationIdAndStaffIdAsync(GetOrganizationId(), staffId, cancellationToken);
        if (staff is null)
        {
            return false;
        }

        staff.IsActive = false;
        staffRepository.Update(staff);
        await staffRepository.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> SetStaffActiveAsync(
        long staffId,
        bool isActive,
        CancellationToken cancellationToken)
    {
        var staff = await staffRepository.GetByOrganizationIdAndStaffIdAsync(
            GetOrganizationId(),
            staffId,
            cancellationToken);
        if (staff is null) return false;

        staff.IsActive = isActive;
        staffRepository.Update(staff);
        await staffRepository.SaveChangesAsync(cancellationToken);
        return true;
    }

    private long GetOrganizationId()
    {
        return organizationContext.OrganizationId
            ?? throw new UnauthorizedAccessException("Organization was not resolved.");
    }

    private static StaffDTO ToDTO(Staff staff)
    {
        return new StaffDTO(
            staff.Id,
            staff.Name,
            staff.PhoneNumber,
            string.Empty,
            staff.StaffType,
            staff.IsActive,
            staff.IsBookable);
    }
}
