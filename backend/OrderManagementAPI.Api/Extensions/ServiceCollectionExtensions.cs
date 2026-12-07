using System.Security.Cryptography;
using Serilog;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using FluentValidation;
using FluentValidation.AspNetCore;
using OrderManagementAPI.Application.Interfaces;
using OrderManagementAPI.Application.Validators.Auth;
using OrderManagementAPI.Application.Validators.Orders;
using OrderManagementAPI.Infrastructure.Data;
using OrderManagementAPI.Infrastructure.Security;
using OrderManagementAPI.Infrastructure.Services;

namespace OrderManagementAPI.Api.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services, IConfiguration configuration)
    {
        services
            .AddDatabaseServices(configuration)
            .AddAuthenticationServices(configuration)
            .AddValidationServices()
            .AddBusinessServices()
            .AddSwaggerServices();

        return services;
    }

    private static IServiceCollection AddDatabaseServices(this IServiceCollection services, IConfiguration configuration)
    {
        // Database__Provider=InMemory permite probar la API sin SQL Server; los datos se pierden al reiniciar
        if (string.Equals(configuration["Database:Provider"], "InMemory", StringComparison.OrdinalIgnoreCase))
        {
            services.AddDbContext<ApplicationDbContext>(options => options.UseInMemoryDatabase("OrderManagementDB"));
            return services;
        }

        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("ConnectionString 'DefaultConnection' no configurada en appsettings.json");

        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseSqlServer(connectionString, sqlOptions =>
            {
                sqlOptions.CommandTimeout(30);
                sqlOptions.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorNumbersToAdd: null);
            }));

        return services;
    }

    private static IServiceCollection AddAuthenticationServices(this IServiceCollection services, IConfiguration configuration)
    {
        var jwtSettings = configuration.GetSection("JwtSettings");
        
        // La clave se define con JwtSettings__SecretKey (variable de entorno o user-secrets).
        // Si falta, se usa una clave aleatoria temporal: los tokens dejan de valer al reiniciar.
        var secretKey = jwtSettings.GetValue<string>("SecretKey");
        if (string.IsNullOrWhiteSpace(secretKey))
        {
            secretKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
            Log.Warning("[JWT] JwtSettings__SecretKey no está definido; se generó una clave temporal para esta ejecución");
        }
        else if (secretKey.Length < 32)
        {
            throw new InvalidOperationException("JwtSettings:SecretKey debe tener al menos 32 caracteres");
        }
        
        var issuer = jwtSettings.GetValue<string>("Issuer") ?? "OrderManagementAPI";
        var audience = jwtSettings.GetValue<string>("Audience") ?? "OrderManagementClient";
        var expirationMinutes = jwtSettings.GetValue<int?>("ExpirationMinutes") ?? 60;

        services.AddSingleton<IJwtTokenService>(provider =>
            new JwtTokenService(secretKey, issuer, audience, expirationMinutes));
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey)),
                    ValidateIssuer = true,
                    ValidIssuer = issuer,
                    ValidateAudience = true,
                    ValidAudience = audience,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.Zero
                };
            });

        services.AddAuthorization();

        return services;
    }

    private static IServiceCollection AddValidationServices(this IServiceCollection services)
    {
        services.AddValidatorsFromAssemblyContaining<UserRegisterValidator>();
        services.AddValidatorsFromAssemblyContaining<UserLoginValidator>();
        services.AddValidatorsFromAssemblyContaining<CreateOrderValidator>();
        services.AddValidatorsFromAssemblyContaining<UpdateOrderValidator>();

        return services;
    }

    private static IServiceCollection AddBusinessServices(this IServiceCollection services)
    {
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IOrderService, OrderService>();
        services.AddScoped<IEmailService, EmailService>();

        return services;
    }

    private static IServiceCollection AddSwaggerServices(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            // Información general de la API
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "📦 Order Management API",
                Version = "v1.0.0",
                Description = "API REST profesional para gestión integral de pedidos"
            });

            // Documentación XML desde comentarios del código
            var xmlFile = Path.Combine(AppContext.BaseDirectory, "OrderManagementAPI.Api.xml");
            if (File.Exists(xmlFile))
            {
                options.IncludeXmlComments(xmlFile);
            }

            // Configuración de autenticación Bearer JWT
            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "Ingresa el token JWT"
            });

            options.AddSecurityRequirement(new OpenApiSecurityRequirement
            {
                {
                    new OpenApiSecurityScheme
                    {
                        Reference = new OpenApiReference
                        {
                            Type = ReferenceType.SecurityScheme,
                            Id = "Bearer"
                        }
                    },
                    Array.Empty<string>()
                }
            });

            // Ordenar endpoints por tags
            options.TagActionsBy(api =>
            {
                if (api.GroupName != null)
                {
                    return new[] { api.GroupName };
                }

                var controllerActionDescriptor = api.ActionDescriptor as Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor;
                return new[] { controllerActionDescriptor?.ControllerName ?? "Unknown" };
            });
        });

        return services;
    }
}
