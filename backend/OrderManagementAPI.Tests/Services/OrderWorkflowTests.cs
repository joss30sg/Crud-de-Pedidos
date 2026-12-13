using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using OrderManagementAPI.Application.DTOs.Orders;
using OrderManagementAPI.Domain.Entities;
using OrderManagementAPI.Infrastructure.Data;
using OrderManagementAPI.Infrastructure.Services;
using Xunit;

namespace OrderManagementAPI.Tests.Services;

/// <summary>
/// Pruebas del flujo completo de un pedido: creación, actualización de artículos,
/// aprobación, rechazo, eliminación lógica y listados.
/// </summary>
public class OrderWorkflowTests
{
    private readonly ApplicationDbContext _context;
    private readonly OrderService _service;
    private readonly User _user;

    public OrderWorkflowTests()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        _context = new ApplicationDbContext(options);
        _service = new OrderService(_context, NullLogger<OrderService>.Instance);
        _user = new User { Username = "cliente", Email = "cliente@pedidos.pe", PasswordHash = "hash" };
        _context.Users.Add(_user);
        _context.SaveChanges();
    }

    private static CreateOrderRequest Pedido(params (string Nombre, int Cantidad, decimal Precio)[] items) => new()
    {
        Description = "Pedido de prueba",
        Items = items.Select(i => new CreateOrderItemRequest { ProductName = i.Nombre, Quantity = i.Cantidad, UnitPrice = i.Precio }).ToList()
    };

    [Fact]
    public void Constructor_SinDependencias_LanzaArgumentNullException()
    {
        var sinContexto = () => new OrderService(null!, NullLogger<OrderService>.Instance);
        var sinLogger = () => new OrderService(_context, null!);

        sinContexto.Should().Throw<ArgumentNullException>();
        sinLogger.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task CreateOrderAsync_CalculaElTotalEIgnoraArticulosSinNombre()
    {
        var pedido = await _service.CreateOrderAsync(_user.Id, Pedido(("  Laptop  ", 2, 1500m), ("", 5, 10m), ("Mouse", 1, 50m)));

        pedido.Total.Should().Be(3050m);
        pedido.Items.Should().HaveCount(2);
        pedido.Items.Select(i => i.ProductName).Should().Contain("Laptop");
        pedido.NumeroPedido.Should().StartWith("ORD-");
        pedido.Cliente.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task CreateOrderAsync_SinArticulos_LanzaExcepcion()
    {
        var act = () => _service.CreateOrderAsync(_user.Id, new CreateOrderRequest { Description = "Vacío", Items = new() });

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*al menos un artículo*");
    }

    [Fact]
    public async Task CreateOrderAsync_ConUsuarioInexistente_LanzaExcepcion()
    {
        var act = () => _service.CreateOrderAsync(9999, Pedido(("Teclado", 1, 80m)));

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("Usuario no encontrado");
    }

    [Fact]
    public async Task UpdateOrderAsync_ReemplazaLosArticulosYRecalculaElTotal()
    {
        var creado = await _service.CreateOrderAsync(_user.Id, Pedido(("Monitor", 1, 700m)));

        var actualizado = await _service.UpdateOrderAsync(creado.Id, _user.Id, new UpdateOrderRequest
        {
            Description = "Pedido corregido",
            Status = (int)OrderStatus.Confirmed,
            Items = new() { new CreateOrderItemRequest { ProductName = "Monitor 27", Quantity = 2, UnitPrice = 900m } }
        });

        actualizado.Should().NotBeNull();
        actualizado!.Total.Should().Be(1800m);
        actualizado.Description.Should().Be("Pedido corregido");
        actualizado.Items.Should().ContainSingle().Which.ProductName.Should().Be("Monitor 27");
    }

    [Fact]
    public async Task UpdateOrderAsync_ConIdsInvalidosOPedidoAjeno_DevuelveNull()
    {
        var creado = await _service.CreateOrderAsync(_user.Id, Pedido(("Silla", 1, 300m)));
        var cambios = new UpdateOrderRequest { Status = 1 };

        (await _service.UpdateOrderAsync(0, _user.Id, cambios)).Should().BeNull();
        (await _service.UpdateOrderAsync(creado.Id, 0, cambios)).Should().BeNull();
        (await _service.UpdateOrderAsync(creado.Id, _user.Id + 100, cambios)).Should().BeNull();
    }

    [Fact]
    public async Task DeleteOrderAsync_ConIdsInvalidosOInexistente_DevuelveFalse()
    {
        (await _service.DeleteOrderAsync(0, _user.Id)).Should().BeFalse();
        (await _service.DeleteOrderAsync(1, 0)).Should().BeFalse();
        (await _service.DeleteOrderAsync(4242, _user.Id)).Should().BeFalse();
    }

    [Fact]
    public async Task GetAllOrdersAsync_DevuelveSoloPedidosActivosMasRecientesPrimero()
    {
        var primero = await _service.CreateOrderAsync(_user.Id, Pedido(("A", 1, 10m)));
        var segundo = await _service.CreateOrderAsync(_user.Id, Pedido(("B", 1, 20m)));
        await _service.CreateOrderAsync(_user.Id, Pedido(("C", 1, 30m)));
        (await _service.DeleteOrderAsync(primero.Id, _user.Id)).Should().BeTrue();

        var todos = await _service.GetAllOrdersAsync();

        todos.Should().HaveCount(2);
        todos.Select(o => o.Id).Should().NotContain(primero.Id).And.Contain(segundo.Id);
    }

    [Fact]
    public async Task ApproveOrderAsync_MarcaElPedidoComoAprobado()
    {
        var creado = await _service.CreateOrderAsync(_user.Id, Pedido(("Impresora", 1, 400m)));

        var aprobado = await _service.ApproveOrderAsync(creado.Id);

        aprobado.Should().NotBeNull();
        var guardado = await _context.Orders.AsNoTracking().SingleAsync(o => o.Id == creado.Id);
        guardado.ApprovalStatus.Should().Be(ApprovalStatus.Approved);
        guardado.ApprovedAt.Should().NotBeNull();
        guardado.RejectionReason.Should().BeNull();
    }

    [Fact]
    public async Task RejectOrderAsync_GuardaElMotivoDelRechazo()
    {
        var creado = await _service.CreateOrderAsync(_user.Id, Pedido(("Escáner", 1, 250m)));

        var rechazado = await _service.RejectOrderAsync(creado.Id, "Sin stock del proveedor");

        rechazado.Should().NotBeNull();
        var guardado = await _context.Orders.AsNoTracking().SingleAsync(o => o.Id == creado.Id);
        guardado.ApprovalStatus.Should().Be(ApprovalStatus.Rejected);
        guardado.RejectionReason.Should().Be("Sin stock del proveedor");
        guardado.ApprovedAt.Should().BeNull();
    }

    [Fact]
    public async Task AprobarORechazar_ConDatosInvalidos_DevuelveNull()
    {
        (await _service.ApproveOrderAsync(0)).Should().BeNull();
        (await _service.ApproveOrderAsync(4242)).Should().BeNull();
        (await _service.RejectOrderAsync(0, "motivo")).Should().BeNull();
        (await _service.RejectOrderAsync(1, "   ")).Should().BeNull();
        (await _service.RejectOrderAsync(4242, "motivo")).Should().BeNull();
    }
}
