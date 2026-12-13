using FluentValidation.TestHelper;
using OrderManagementAPI.Application.DTOs.Auth;
using OrderManagementAPI.Application.DTOs.Orders;
using OrderManagementAPI.Application.Validators.Auth;
using OrderManagementAPI.Application.Validators.Orders;
using Xunit;

namespace OrderManagementAPI.Tests.Validation;

/// <summary>
/// Pruebas de los validadores reales de FluentValidation de pedidos y autenticación.
/// </summary>
public class ValidatorsTests
{
    private static CreateOrderItemRequest Item(string nombre = "Laptop", int cantidad = 1, decimal precio = 100m) =>
        new() { ProductName = nombre, Quantity = cantidad, UnitPrice = precio };

    [Fact]
    public void CreateOrder_Valido_NoTieneErrores()
    {
        new CreateOrderValidator()
            .TestValidate(new CreateOrderRequest { Description = "Pedido", Items = new() { Item(), Item("", 0, 0) } })
            .ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void CreateOrder_SinDescripcionNiArticulos_ReportaErrores()
    {
        var resultado = new CreateOrderValidator().TestValidate(new CreateOrderRequest { Description = "", Items = new() });

        resultado.ShouldHaveValidationErrorFor(x => x.Description);
        resultado.ShouldHaveValidationErrorFor(x => x.Items);
    }

    [Fact]
    public void CreateOrder_ConArticulosIncompletosOInvalidos_ReportaErrores()
    {
        var validador = new CreateOrderValidator();

        validador.TestValidate(new CreateOrderRequest { Description = "X", Items = new() { Item("", 1, 1) } })
            .ShouldHaveValidationErrorFor(x => x.Items);
        validador.TestValidate(new CreateOrderRequest { Description = "X", Items = new() { Item("Mouse", 0, 10m) } })
            .ShouldHaveValidationErrorFor("Items[0]");
        validador.TestValidate(new CreateOrderRequest { Description = "X", Items = new() { Item("Mouse", 1, 0m) } })
            .ShouldHaveValidationErrorFor("Items[0]");
        validador.TestValidate(new CreateOrderRequest { Description = new string('d', 501), Items = new() { Item() } })
            .ShouldHaveValidationErrorFor(x => x.Description);
    }

    [Fact]
    public void CreateOrderItem_ReglasDelArticulo()
    {
        var validador = new CreateOrderItemValidator();

        validador.TestValidate(Item()).ShouldNotHaveAnyValidationErrors();
        var resultado = validador.TestValidate(Item(new string('p', 201), 0, 0m));
        resultado.ShouldHaveValidationErrorFor(x => x.ProductName);
        resultado.ShouldHaveValidationErrorFor(x => x.Quantity);
        resultado.ShouldHaveValidationErrorFor(x => x.UnitPrice);
        validador.TestValidate(Item("")).ShouldHaveValidationErrorFor(x => x.ProductName);
    }

    [Fact]
    public void UpdateOrder_ReglasDeEstadoDescripcionYArticulos()
    {
        var validador = new UpdateOrderValidator();

        validador.TestValidate(new UpdateOrderRequest { Status = 2 }).ShouldNotHaveAnyValidationErrors();
        validador.TestValidate(new UpdateOrderRequest { Status = 2, Items = new() { Item() } }).ShouldNotHaveAnyValidationErrors();
        validador.TestValidate(new UpdateOrderRequest { Status = 9 }).ShouldHaveValidationErrorFor(x => x.Status);
        validador.TestValidate(new UpdateOrderRequest { Status = 1, Description = new string('d', 501) })
            .ShouldHaveValidationErrorFor(x => x.Description);
        validador.TestValidate(new UpdateOrderRequest { Status = 1, Items = new() { Item("Mouse", 0, 0m) } })
            .ShouldHaveValidationErrorFor(x => x.Items);
    }

    [Fact]
    public void Register_ExigeUsuarioEmailYContrasenaSegura()
    {
        var validador = new UserRegisterValidator();

        validador.TestValidate(new UserRegisterRequest { Username = "cliente", Email = "cliente@pedidos.pe", Password = "Segura123" })
            .ShouldNotHaveAnyValidationErrors();

        var resultado = validador.TestValidate(new UserRegisterRequest { Username = "ab", Email = "no-es-email", Password = "debil" });
        resultado.ShouldHaveValidationErrorFor(x => x.Username);
        resultado.ShouldHaveValidationErrorFor(x => x.Email);
        resultado.ShouldHaveValidationErrorFor(x => x.Password);

        validador.TestValidate(new UserRegisterRequest { Username = new string('u', 51), Email = "", Password = "" })
            .ShouldHaveValidationErrorFor(x => x.Username);
        validador.TestValidate(new UserRegisterRequest { Username = "cliente", Email = "a@b.pe", Password = "sinmayuscula1" })
            .ShouldHaveValidationErrorFor(x => x.Password);
    }

    [Fact]
    public void Login_ExigeUsuarioYContrasena()
    {
        var validador = new UserLoginValidator();

        validador.TestValidate(new UserLoginRequest { Username = "cliente", Password = "x" }).ShouldNotHaveAnyValidationErrors();
        var resultado = validador.TestValidate(new UserLoginRequest { Username = "", Password = "" });
        resultado.ShouldHaveValidationErrorFor(x => x.Username);
        resultado.ShouldHaveValidationErrorFor(x => x.Password);
    }
}
