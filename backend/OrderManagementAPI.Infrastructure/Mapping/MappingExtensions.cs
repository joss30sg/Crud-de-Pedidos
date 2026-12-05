using OrderManagementAPI.Application.DTOs.Auth;
using OrderManagementAPI.Application.DTOs.Orders;
using OrderManagementAPI.Domain.Entities;

namespace OrderManagementAPI.Infrastructure.Mapping;

/// <summary>
/// Mapeo explícito entre entidades y DTOs (reemplaza a AutoMapper).
/// </summary>
public static class MappingExtensions
{
    public static UserResponse ToResponse(this User user) => new()
    {
        Id = user.Id,
        Username = user.Username,
        Email = user.Email,
        Role = user.Role.ToString(),
        IsActive = user.IsActive,
        CreatedAt = user.CreatedAt
    };

    public static OrderResponse ToResponse(this Order order) => new()
    {
        Id = order.Id,
        NumeroPedido = order.OrderNumber,
        Cliente = order.User != null ? order.User.Username : "Sin asignar",
        Fecha = order.CreatedAt.ToString("yyyy-MM-dd"),
        Total = order.TotalAmount,
        Estado = GetStatusLabel(order.Status),
        Description = order.Description,
        Items = order.Items.Select(i => i.ToDto()).ToList()
    };

    public static List<OrderResponse> ToResponse(this IEnumerable<Order> orders) =>
        orders.Select(o => o.ToResponse()).ToList();

    public static OrderItemDto ToDto(this OrderItem item) => new()
    {
        Id = item.Id,
        ProductName = item.ProductName,
        Quantity = item.Quantity,
        UnitPrice = item.UnitPrice,
        // Asegurar que TotalPrice siempre se calcula
        TotalPrice = item.TotalPrice > 0 ? item.TotalPrice : item.Quantity * item.UnitPrice
    };

    private static string GetStatusLabel(OrderStatus status) => status switch
    {
        OrderStatus.Pending => "Registrado",
        OrderStatus.Confirmed => "Confirmado",
        OrderStatus.Shipped => "Enviado",
        OrderStatus.Delivered => "Entregado",
        OrderStatus.Cancelled => "Cancelado",
        _ => "Desconocido"
    };
}
