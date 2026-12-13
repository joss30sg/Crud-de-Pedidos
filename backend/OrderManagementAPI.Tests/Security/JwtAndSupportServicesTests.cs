using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrderManagementAPI.Application.DTOs.Auth;
using OrderManagementAPI.Application.Interfaces;
using OrderManagementAPI.Domain.Entities;
using OrderManagementAPI.Infrastructure.Data;
using OrderManagementAPI.Infrastructure.Security;
using OrderManagementAPI.Infrastructure.Services;
using Xunit;

namespace OrderManagementAPI.Tests.Security;

/// <summary>
/// Pruebas del servicio JWT, del envío de correos simulado, de la recuperación de contraseña y del seeder.
/// </summary>
public class JwtAndSupportServicesTests
{
    private const string Secret = "clave-de-pruebas-de-al-menos-32-caracteres!!";

    [Fact]
    public void GenerateToken_IncluyeLosClaimsDelUsuarioYEsValido()
    {
        var service = new JwtTokenService(Secret, "pedidos-api", "pedidos-web", expirationMinutes: 30);

        var token = service.GenerateToken(7, "cliente", "Admin");

        service.ValidateToken(token).Should().BeTrue();
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
        jwt.Issuer.Should().Be("pedidos-api");
        jwt.Audiences.Should().Contain("pedidos-web");
        jwt.Claims.Should().Contain(c => c.Type == ClaimTypes.Role && c.Value == "Admin");
        jwt.Claims.Should().Contain(c => c.Type == "UserId" && c.Value == "7");
        jwt.ValidTo.Should().BeCloseTo(DateTime.UtcNow.AddMinutes(30), TimeSpan.FromMinutes(1));
    }

    [Fact]
    public void ValidateToken_RechazaTokensAlteradosDeOtraClaveOAudiencia()
    {
        var service = new JwtTokenService(Secret, "pedidos-api", "pedidos-web");
        var otraClave = new JwtTokenService("otra-clave-distinta-de-al-menos-32-caracteres", "pedidos-api", "pedidos-web");
        var otraAudiencia = new JwtTokenService(Secret, "pedidos-api", "otra-web");
        var token = service.GenerateToken(1, "cliente");

        service.ValidateToken(token + "x").Should().BeFalse();
        service.ValidateToken("no-es-un-jwt").Should().BeFalse();
        otraClave.ValidateToken(token).Should().BeFalse();
        otraAudiencia.ValidateToken(token).Should().BeFalse();
    }

    [Fact]
    public void ValidateToken_RechazaTokensExpirados()
    {
        var expirado = new JwtTokenService(Secret, "pedidos-api", "pedidos-web", expirationMinutes: -5);

        expirado.ValidateToken(expirado.GenerateToken(1, "cliente")).Should().BeFalse();
    }

    [Fact]
    public async Task EmailService_SinSmtpConfigurado_SimulaElEnvio()
    {
        var service = new EmailService(NullLogger<EmailService>.Instance);

        (await service.SendEmailAsync("cliente@pedidos.pe", "Asunto", "<p>Hola</p>")).Should().BeTrue();
        (await service.SendPasswordResetEmailAsync("cliente@pedidos.pe", "token-123", "https://pedidos/reset?t=token-123")).Should().BeTrue();
    }

    private static ApplicationDbContext NuevoContexto() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    [Fact]
    public async Task ForgotPassword_SiempreRespondeConMensajeGenerico()
    {
        using var context = NuevoContexto();
        context.Users.Add(new User { Username = "cliente", Email = "cliente@pedidos.pe", PasswordHash = "hash" });
        await context.SaveChangesAsync();
        var service = new AuthService(context, Mock.Of<IJwtTokenService>(), NullLogger<AuthService>.Instance);

        var existente = await service.ForgotPasswordAsync(new ForgotPasswordRequest { Email = "cliente@pedidos.pe" });
        var inexistente = await service.ForgotPasswordAsync(new ForgotPasswordRequest { Email = "nadie@pedidos.pe" });

        existente.Success.Should().BeTrue();
        inexistente.Success.Should().BeTrue();
        // No revela si la cuenta existe: el mensaje solo cambia por el correo escrito
        existente.Message.Replace("cliente@pedidos.pe", "").Should().Be(inexistente.Message.Replace("nadie@pedidos.pe", ""));
    }

    [Fact]
    public async Task ResetPassword_ExigeQueLasContrasenasCoincidan()
    {
        using var context = NuevoContexto();
        var service = new AuthService(context, Mock.Of<IJwtTokenService>(), NullLogger<AuthService>.Instance);

        var distintas = await service.ResetPasswordAsync(new ResetPasswordRequest { Token = "t", NewPassword = "Nueva123", ConfirmPassword = "Otra123" });
        distintas.Success.Should().BeFalse();
        distintas.Message.Should().Contain("no coinciden");

        var iguales = await service.ResetPasswordAsync(new ResetPasswordRequest { Token = "t", NewPassword = "Nueva123", ConfirmPassword = "Nueva123" });
        iguales.Success.Should().BeTrue();
    }

    [Fact]
    public void AuthService_SinDependencias_LanzaArgumentNullException()
    {
        using var context = NuevoContexto();
        var jwt = Mock.Of<IJwtTokenService>();
        var logger = NullLogger<AuthService>.Instance;

        ((Action)(() => new AuthService(null!, jwt, logger))).Should().Throw<ArgumentNullException>();
        ((Action)(() => new AuthService(context, null!, logger))).Should().Throw<ArgumentNullException>();
        ((Action)(() => new AuthService(context, jwt, null!))).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task DatabaseSeeder_CreaAlAdministradorUnaSolaVez()
    {
        using var context = NuevoContexto();

        await DatabaseSeeder.SeedAsync(context, NullLogger.Instance, "Admin#Prueba2026");
        await DatabaseSeeder.SeedAsync(context, NullLogger.Instance, "Otra#Clave2026");

        var admin = await context.Users.SingleAsync();
        admin.Username.Should().Be("admin");
        admin.Role.Should().Be(UserRole.Admin);
        PasswordHasher.Verify("Admin#Prueba2026", admin.PasswordHash).Should().BeTrue();
    }

    [Fact]
    public async Task DatabaseSeeder_SinContrasenaConfigurada_GeneraUnaAleatoria()
    {
        using var context = NuevoContexto();

        await DatabaseSeeder.SeedAsync(context, NullLogger.Instance);

        var admin = await context.Users.SingleAsync();
        admin.PasswordHash.Should().NotBeNullOrEmpty();
        PasswordHasher.Verify("", admin.PasswordHash).Should().BeFalse();
    }

    [Fact]
    public void PasswordResetToken_EsValidoSoloSiNoSeUsoYNoExpiro()
    {
        var user = new User { Username = "cliente", Email = "c@p.pe", PasswordHash = "hash" };

        new PasswordResetToken { User = user, Token = "a", ExpiresAt = DateTime.UtcNow.AddHours(1) }.IsValid.Should().BeTrue();
        new PasswordResetToken { User = user, Token = "b", ExpiresAt = DateTime.UtcNow.AddHours(-1) }.IsValid.Should().BeFalse();
        new PasswordResetToken { User = user, Token = "c", ExpiresAt = DateTime.UtcNow.AddHours(1), IsUsed = true, UsedAt = DateTime.UtcNow }.IsValid.Should().BeFalse();
    }
}
