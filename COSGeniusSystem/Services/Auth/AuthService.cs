using System.Collections.Concurrent;
using System.Security.Cryptography;
using COSGeniusSystem.Commons;
using COSGeniusSystem.DTOs;
using COSGeniusSystem.Exceptions;
using COSGeniusSystem.Models;
using COSGeniusSystem.Data;
using Microsoft.EntityFrameworkCore;

namespace COSGeniusSystem.Services;

public class AuthService : IAuthService
{
    private readonly ApplicationDbContext _context;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ITokenService _tokenService;
    private readonly ITokenBlacklistService _tokenBlacklistService;
    private readonly ILogger<AuthService> _logger;
    private static readonly ConcurrentDictionary<string, (int UserId, DateTime ExpiresAt)> _resetTokens = new();

    public AuthService(
        ApplicationDbContext context,
        IPasswordHasher passwordHasher,
        ITokenService tokenService,
        ITokenBlacklistService tokenBlacklistService,
        ILogger<AuthService> logger)
    {
        _context = context;
        _passwordHasher = passwordHasher;
        _tokenService = tokenService;
        _tokenBlacklistService = tokenBlacklistService;
        _logger = logger;
    }

    public async Task<AuthResponseDto> RegisterAsync(RegisterRequestDto request, CancellationToken ct = default)
    {
        // Check if username already exists
        if (await _context.Users.AnyAsync(u => u.Username.ToLower() == request.Username.ToLower(), ct))
        {
            throw new ConflictException($"Username '{request.Username}' is already in use.");
        }

        // Check if email already exists
        if (!string.IsNullOrWhiteSpace(request.Email) && await _context.Users.AnyAsync(u => u.Email != null && u.Email.ToLower() == request.Email.ToLower(), ct))
        {
            throw new ConflictException($"Email '{request.Email}' is already registered.");
        }

        // Determine role to assign
        var targetRoleCode = string.IsNullOrWhiteSpace(request.RoleCode)
            ? throw new BadRequestException("Role code is required.")
            : request.RoleCode.Trim().ToUpper();

        var role = await _context.Roles.FirstOrDefaultAsync(r => r.RoleCode.ToUpper() == targetRoleCode.ToUpper(), ct);
        if (role == null)
        {
            // Seed the role if it doesn't exist
            role = new Role
            {
                RoleCode = targetRoleCode,
                RoleName = targetRoleCode,
                Description = $"Role for {targetRoleCode}"
            };
            await _context.Roles.AddAsync(role, ct);
            await _context.SaveChangesAsync(ct);
        }

        var newUser = new User
        {
            Username = request.Username.Trim(),
            PasswordHash = _passwordHasher.HashPassword(request.Password),
            FullName = request.FullName.Trim(),
            Email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim().ToLower(),
            Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim(),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        newUser.UserRoles.Add(new UserRole
        {
            RoleId = role.RoleId,
            AssignedAt = DateTime.UtcNow
        });

        await _context.Users.AddAsync(newUser, ct);
        await _context.SaveChangesAsync(ct);

        _logger.LogInformation("New user registered successfully with ID: {UserId}, Role: {RoleCode}", newUser.UserId, role.RoleCode);

        var roles = new List<string> { role.RoleCode };
        var (token, expiresIn) = _tokenService.GenerateToken(newUser, roles);

        return new AuthResponseDto
        {
            AccessToken = token,
            TokenType = "Bearer",
            ExpiresIn = expiresIn,
            User = MapToUserInfoResponseDto(newUser, roles)
        };
    }

    public async Task<AuthResponseDto> LoginAsync(LoginRequestDto request, CancellationToken ct = default)
    {
        var user = await _context.Users.Include(u => u.UserRoles).ThenInclude(ur => ur.Role).Include(u => u.Doctor).FirstOrDefaultAsync(u => u.Username.ToLower() == request.Username.ToLower(), ct);
        if (user == null || !_passwordHasher.VerifyPassword(request.Password, user.PasswordHash))
        {
            throw new UnauthorizedException("Incorrect username or password.");
        }

        if (!user.IsActive)
        {
            throw new ForbiddenException("The account has been disabled. Please contact an administrator.");
        }

        var roles = user.UserRoles.Select(ur => ur.Role.RoleCode).ToList();
        var (token, expiresIn) = _tokenService.GenerateToken(user, roles);

        _logger.LogInformation("User logged in successfully: {Username}", user.Username);

        return new AuthResponseDto
        {
            AccessToken = token,
            TokenType = "Bearer",
            ExpiresIn = expiresIn,
            User = MapToUserInfoResponseDto(user, roles)
        };
    }

    public Task LogoutAsync(string? rawAuthorizationHeader)
    {
        if (string.IsNullOrWhiteSpace(rawAuthorizationHeader))
        {
            return Task.CompletedTask;
        }

        var token = rawAuthorizationHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? rawAuthorizationHeader["Bearer ".Length..].Trim()
            : rawAuthorizationHeader.Trim();

        if (!string.IsNullOrWhiteSpace(token))
        {
            var remaining = _tokenService.GetTokenRemainingLifetime(token);
            _tokenBlacklistService.BlacklistToken(token, remaining);
            _logger.LogInformation("Token blacklisted successfully for remaining duration: {Duration}", remaining);
        }

        return Task.CompletedTask;
    }

    public async Task<UserInfoResponseDto> GetCurrentUserProfileAsync(int userId, CancellationToken ct = default)
    {
        var user = await _context.Users.Include(u => u.UserRoles).ThenInclude(ur => ur.Role).Include(u => u.Doctor).FirstOrDefaultAsync(u => u.UserId == userId, ct);
        if (user == null)
        {
            throw new NotFoundException($"User {userId} was not found.");
        }

        var roles = user.UserRoles.Select(ur => ur.Role.RoleCode).ToList();
        return MapToUserInfoResponseDto(user, roles);
    }

    public async Task<UserInfoResponseDto> UpdateProfileAsync(int userId, UpdateProfileRequestDto request, CancellationToken ct = default)
    {
        var user = await _context.Users.Include(u => u.UserRoles).ThenInclude(ur => ur.Role).Include(u => u.Doctor).FirstOrDefaultAsync(u => u.UserId == userId, ct);
        if (user == null)
        {
            throw new NotFoundException($"User {userId} was not found.");
        }

        if (!string.IsNullOrWhiteSpace(request.Email))
        {
            var email = request.Email.Trim().ToLower();
            var existingByEmail = await _context.Users.Include(u => u.UserRoles).ThenInclude(ur => ur.Role).FirstOrDefaultAsync(u => u.Email != null && u.Email.ToLower() == email.ToLower(), ct);
            if (existingByEmail != null && existingByEmail.UserId != userId)
            {
                throw new ConflictException($"Email '{request.Email}' đã được sử dụng bởi tài khoản khác.");
            }
            user.Email = email;
        }
        else
        {
            user.Email = null;
        }

        if (!string.IsNullOrWhiteSpace(request.Phone))
        {
            user.Phone = request.Phone.Trim();
        }
        else
        {
            user.Phone = null;
        }

        if (!string.IsNullOrWhiteSpace(request.FullName))
        {
            user.FullName = request.FullName.Trim();
            if (user.Doctor != null)
            {
                user.Doctor.FullName = user.FullName;
            }
        }

        if (!string.IsNullOrWhiteSpace(request.NewPassword))
        {
            if (string.IsNullOrWhiteSpace(request.CurrentPassword))
            {
                throw new BadRequestException("Vui lòng nhập mật khẩu hiện tại để đổi mật khẩu.");
            }

            if (!_passwordHasher.VerifyPassword(request.CurrentPassword, user.PasswordHash))
            {
                throw new BadRequestException("Mật khẩu hiện tại không chính xác.");
            }

            user.PasswordHash = _passwordHasher.HashPassword(request.NewPassword.Trim());
        }

        await _context.SaveChangesAsync(ct);

        _logger.LogInformation("Profile updated successfully for userId: {UserId}", user.UserId);

        var roles = user.UserRoles.Select(ur => ur.Role.RoleCode).ToList();
        return MapToUserInfoResponseDto(user, roles);
    }

    public async Task<ForgotPasswordResponseDto> ForgotPasswordAsync(ForgotPasswordRequestDto request, CancellationToken ct = default)
    {
        var username = request.Username.Trim().ToLower();
        var email = request.Email.Trim().ToLower();
        var phone = request.Phone.Trim();

        var user = await _context.Users.FirstOrDefaultAsync(
            u => u.Username.ToLower() == username
              && u.Email != null && u.Email.ToLower() == email
              && u.Phone != null && u.Phone.Trim() == phone,
            ct);

        if (user == null)
        {
            throw new BadRequestException("Thông tin tài khoản (tên đăng nhập, email hoặc số điện thoại) không khớp.");
        }

        if (!user.IsActive)
        {
            throw new ForbiddenException("Tài khoản đã bị vô hiệu hóa. Vui lòng liên hệ quản trị viên.");
        }

        // Prune expired tokens opportunistically.
        var now = DateTime.UtcNow;
        foreach (var entry in _resetTokens)
        {
            if (entry.Value.ExpiresAt <= now)
            {
                _resetTokens.TryRemove(entry.Key, out _);
            }
        }

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        const int expiresInSeconds = 900;
        _resetTokens[token] = (user.UserId, now.AddSeconds(expiresInSeconds));

        _logger.LogInformation("Password reset token generated for userId: {UserId}", user.UserId);

        return new ForgotPasswordResponseDto
        {
            ResetToken = token,
            ExpiresInSeconds = expiresInSeconds,
            Username = user.Username
        };
    }

    public async Task ResetPasswordAsync(ResetPasswordRequestDto request, CancellationToken ct = default)
    {
        var token = request.ResetToken.Trim();
        if (!_resetTokens.TryRemove(token, out var entry) || entry.ExpiresAt <= DateTime.UtcNow)
        {
            throw new BadRequestException("Phiên đặt lại mật khẩu không hợp lệ hoặc đã hết hạn. Vui lòng xác minh lại.");
        }

        var newPassword = request.NewPassword.Trim();
        if (newPassword.Length < 6)
        {
            throw new BadRequestException("Mật khẩu mới phải có ít nhất 6 ký tự.");
        }

        var user = await _context.Users.FirstOrDefaultAsync(u => u.UserId == entry.UserId, ct);
        if (user == null)
        {
            throw new NotFoundException("Không tìm thấy tài khoản.");
        }

        if (!user.IsActive)
        {
            throw new ForbiddenException("Tài khoản đã bị vô hiệu hóa.");
        }

        user.PasswordHash = _passwordHasher.HashPassword(newPassword);
        await _context.SaveChangesAsync(ct);

        _logger.LogInformation("Password reset completed for userId: {UserId}", user.UserId);
    }

    private static UserInfoResponseDto MapToUserInfoResponseDto(User user, List<string> roles)
    {
        return new UserInfoResponseDto
        {
            UserId = user.UserId,
            Username = user.Username,
            FullName = user.FullName,
            Email = user.Email,
            Phone = user.Phone,
            IsActive = user.IsActive,
            CreatedAt = user.CreatedAt,
            Roles = roles,
            Specialization = user.Doctor?.Specialization,
            LicenseNumber = user.Doctor?.LicenseNumber
        };
    }
}
