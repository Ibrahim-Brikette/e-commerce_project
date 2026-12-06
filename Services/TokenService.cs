using e_commerce.Models.DTOs.Auth;
using e_commerce.Models.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
namespace e_commerce.Services
{
    public interface ITokenService
    {
        Task<string> GenerateAccessTokenAsync(User user);
        string GenerateRefreshToken();
        string HashToken(string rawToken);
    }
    public class TokenService : ITokenService
    {
        private readonly IConfiguration _config;
        private readonly UserManager<User> _userManager;
        private readonly RoleManager<Role> _roleManager;
        public TokenService(IConfiguration config, UserManager<User> user, RoleManager<Role> role)
        {
            _config = config;
            _userManager = user;
            _roleManager = role;


        }
        public async Task<string> GenerateAccessTokenAsync(User user)
        {
            var jwtSettings = _config.GetSection("JwtSettings");
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings["secretKey"]));
            var claims = new List<Claim>
            {
                new Claim(JwtRegisteredClaimNames.Sub , user.Id.ToString()),
                new(JwtRegisteredClaimNames.Email , user.Email.ToString()),
                new(JwtRegisteredClaimNames.Jti , Guid.NewGuid().ToString())
            };
            var roles = await _userManager.GetRolesAsync(user);
            foreach ( var roleName in roles)
            {
                claims.Add(new Claim(ClaimTypes.Role, roleName));
                //roleName is the role but roleClaim is the permission
                var role = await _roleManager.FindByNameAsync(roleName);
                if(role != null)
                {
                    var roleClaims = await _roleManager.GetClaimsAsync(role);
                    claims.AddRange(roleClaims);
                }
                
               
                
            }
            // Permissions given directly to this user by an admin (AspNetUserClaims)
            var userClaims = await _userManager.GetClaimsAsync(user);
            claims.AddRange(userClaims.Where(c => c.Type == Permissions.ClaimType));

            // A permission can come from several roles and from the user: keep each one once
            claims = claims.DistinctBy(c => (c.Type, c.Value)).ToList();

            var descriptor = new SecurityTokenDescriptor
            {
                Subject = new ClaimsIdentity(claims),
                Expires = DateTime.UtcNow.AddMinutes(double.Parse(jwtSettings["AccessTokenExpirationMinutes"]!)),
                Issuer = jwtSettings["Issuer"],
                Audience = jwtSettings["Audience"],
                SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256)

            };
            return new JsonWebTokenHandler().CreateToken(descriptor);
        }
        public string GenerateRefreshToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        public string HashToken(string rawToken) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));

    }
}
