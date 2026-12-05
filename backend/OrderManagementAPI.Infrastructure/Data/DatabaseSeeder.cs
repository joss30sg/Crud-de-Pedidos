using System.Security.Cryptography;
using OrderManagementAPI.Domain.Entities;
using OrderManagementAPI.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace OrderManagementAPI.Infrastructure.Data;

/// <summary>
/// Clase de semilla de datos para llenar la base de datos.
/// Solo crea el usuario administrador. Los demás usuarios se registran a través de la aplicación.
/// </summary>
public static class DatabaseSeeder
{
    /// <summary>
    /// Siembra datos iniciales en la base de datos si aún no existen.
    /// Crea el usuario administrador del sistema.
    /// </summary>
    public static async Task SeedAsync(
        ApplicationDbContext context,
        ILogger logger,
        string? adminPassword = null)
    {
        try
        {
            if (await context.Users.AnyAsync())
            {
                logger.LogInformation("[BD] Usuario administrador ya existe");
                return;
            }

            logger.LogInformation("[SEEDING] Creando usuario administrador...");

            // La contraseña viene de configuración (Seed__AdminPassword).
            // Si no se define, se genera una aleatoria y se muestra una vez en el log.
            var adminPass = adminPassword;
            if (string.IsNullOrWhiteSpace(adminPass))
            {
                adminPass = "Aa1!" + Convert.ToHexString(RandomNumberGenerator.GetBytes(8));
                logger.LogWarning(
                    "[SEEDING] Seed__AdminPassword no está definido. Contraseña generada para 'admin': {Password}",
                    adminPass);
            }

            // Crear usuario administrador
            var users = new List<User>
            {
                // Administrador del sistema
                new User
                {
                    Username = "admin",
                    Email = "admin@ordermanagement.com",
                    PasswordHash = PasswordHasher.Hash(adminPass),
                    Role = UserRole.Admin,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow
                }
            };

            context.Users.AddRange(users);
            await context.SaveChangesAsync();

            logger.LogInformation($"[OK] Usuario administrador creado correctamente");
            logger.LogInformation("[OK] Seeding completado - Los usuarios adicionales se registran a través de la aplicación");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "[ERROR] Seeding fallido: {Message}", ex.Message);
            throw;
        }
    }
}
