using LegacyOrders.Data;
using LegacyOrders.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LegacyOrders.Controllers;

[ApiController]
[Route("api/orders")]
public class OrderController : ControllerBase
{
    private readonly LegacyDbContext _db;
    private readonly ILogger<OrderController> _logger;
    private readonly IConfiguration _config;

    public OrderController(LegacyDbContext db, ILogger<OrderController> logger, IConfiguration config)
    {
        _db = db;
        _logger = logger;
        _config = config;
    }

    [HttpPost]
    public async Task<object> CreateOrder([FromBody] OrderRequest req)
    {
        _logger.LogInformation("CreateOrder called");

        // validate request
        if (req == null)
        {
            Response.StatusCode = 400;
            return new { success = false, error = "Request body is required" };
        }
        if (req.CustomerId <= 0)
        {
            Response.StatusCode = 400;
            return new { success = false, error = "CustomerId is required" };
        }
        if (req.Items == null || req.Items.Count == 0)
        {
            Response.StatusCode = 400;
            return new { success = false, error = "Order must contain at least one item" };
        }
        foreach (var l in req.Items)
        {
            if (l.Quantity <= 0)
            {
                Response.StatusCode = 400;
                return new { success = false, error = "Quantity must be greater than zero for product " + l.ProductId };
            }
            if (l.Quantity > 100)
            {
                Response.StatusCode = 400;
                return new { success = false, error = "Maximum 100 units per product" };
            }
        }
        if (req.Items.Select(x => x.ProductId).Distinct().Count() != req.Items.Count)
        {
            Response.StatusCode = 400;
            return new { success = false, error = "Duplicate products in order" };
        }

        var shipMethod = string.IsNullOrWhiteSpace(req.ShippingMethod) ? "standard" : req.ShippingMethod.ToLower();
        if (shipMethod != "standard" && shipMethod != "express")
        {
            Response.StatusCode = 400;
            return new { success = false, error = "Unknown shipping method " + req.ShippingMethod };
        }

        // load customer
        var c = _db.Customers.FirstOrDefault(x => x.Id == req.CustomerId);
        if (c == null)
        {
            Response.StatusCode = 404;
            return new { success = false, error = "Customer not found" };
        }
        if (!c.IsActive)
        {
            Response.StatusCode = 403;
            return new { success = false, error = "Customer account is inactive" };
        }

        // load products and check stock
        var products = new Dictionary<int, Product>();
        foreach (var l in req.Items)
        {
            var p = _db.Products.FirstOrDefault(x => x.Id == l.ProductId);
            if (p == null)
            {
                Response.StatusCode = 404;
                return new { success = false, error = "Product " + l.ProductId + " not found" };
            }
            if (!p.IsActive)
            {
                Response.StatusCode = 400;
                return new { success = false, error = "Product " + p.Name + " is no longer available" };
            }
            if (l.Quantity >= p.StockQuantity)
            {
                Response.StatusCode = 409;
                return new { success = false, error = "Insufficient stock for " + p.Name + ". Available: " + p.StockQuantity };
            }
            products[p.Id] = p;
        }

        // pricing
        decimal subtotal = 0;
        decimal lineDiscounts = 0;
        var orderItems = new List<OrderItem>();
        foreach (var l in req.Items)
        {
            var p = products[l.ProductId];
            var lineAmt = p.UnitPrice * l.Quantity;
            decimal lineDisc = 0;
            if (l.Quantity >= 10)
            {
                lineDisc = Math.Round(lineAmt * 0.05m, 2);
            }
            subtotal += lineAmt;
            lineDiscounts += lineDisc;
            orderItems.Add(new OrderItem
            {
                ProductId = p.Id,
                Quantity = l.Quantity,
                UnitPrice = p.UnitPrice,
                LineDiscount = lineDisc,
                LineTotal = lineAmt - lineDisc
            });
        }

        // customer tier discount
        decimal tierDisc = 0;
        if (c.Tier == "Gold")
        {
            tierDisc = Math.Round(subtotal * 0.10m, 2);
        }
        else if (c.Tier == "Silver")
        {
            tierDisc = Math.Round(subtotal * 0.05m, 2);
        }

        // coupon
        decimal couponDisc = 0;
        Coupon coupon = null;
        if (!string.IsNullOrWhiteSpace(req.CouponCode))
        {
            coupon = _db.Coupons.FirstOrDefault(x => x.Code == req.CouponCode.Trim().ToUpper());
            if (!coupon.IsActive || coupon.ExpiresAtUtc < DateTime.UtcNow)
            {
                Response.StatusCode = 400;
                return new { success = false, error = "Coupon " + req.CouponCode + " is expired or inactive" };
            }
            if (coupon.MaxUses.HasValue && coupon.TimesUsed >= coupon.MaxUses.Value)
            {
                Response.StatusCode = 400;
                return new { success = false, error = "Coupon usage limit reached" };
            }
            if (subtotal < coupon.MinimumOrderAmount)
            {
                Response.StatusCode = 400;
                return new { success = false, error = "Order must be at least " + coupon.MinimumOrderAmount + " to use this coupon" };
            }
            couponDisc = Math.Round(subtotal * coupon.PercentOff / 100m, 2);
        }

        var totalDisc = lineDiscounts + tierDisc + couponDisc;
        if (totalDisc > subtotal) totalDisc = subtotal;

        // shipping
        decimal stdRate = 9.99m;
        decimal expRate = 19.99m;
        decimal freeOver = 100m;
        try
        {
            stdRate = decimal.Parse(_config["Shipping:StandardRate"]);
            expRate = decimal.Parse(_config["Shipping:ExpressRate"]);
            freeOver = decimal.Parse(_config["Shipping:FreeShippingThreshold"]);
        }
        catch { }

        decimal ship = 0;
        if (shipMethod == "express")
        {
            ship = expRate;
        }
        else
        {
            if (subtotal >= freeOver)
            {
                ship = 0;
            }
            else
            {
                ship = stdRate;
            }
        }

        var taxable = subtotal - totalDisc;
        var tax = Math.Round(taxable * 0.08m, 2);
        var total = taxable + ship + tax;

        // create order
        var o = new Order
        {
            CustomerId = c.Id,
            CreatedAtUtc = DateTime.UtcNow,
            Status = "Pending",
            ShippingMethod = shipMethod,
            Subtotal = subtotal,
            Discount = totalDisc,
            ShippingCost = ship,
            Tax = tax,
            Total = total,
            CouponCode = coupon?.Code,
            Notes = req.Notes,
            Items = orderItems
        };
        _db.Orders.Add(o);

        // update inventory
        foreach (var l in req.Items)
        {
            var p = products[l.ProductId];
            p.StockQuantity = p.StockQuantity - l.Quantity;
            if (p.StockQuantity < 5)
            {
                _logger.LogWarning("Low stock for product " + p.Id + ": " + p.StockQuantity);
            }
        }

        if (coupon != null)
        {
            coupon.TimesUsed = coupon.TimesUsed + 1;
        }

        try
        {
            _db.SaveChanges();
        }
        catch { }

        // audit
        try
        {
            _db.OrderAudits.Add(new OrderAudit
            {
                OrderId = o.Id,
                Action = "OrderCreated",
                Details = "Order " + o.Id + " created for customer " + c.Email + " total " + total,
                CreatedAtUtc = DateTime.UtcNow
            });
            _db.SaveChanges();
        }
        catch { }

        // loyalty points: 1 point per whole currency unit spent
        try
        {
            c.LoyaltyPoints = c.LoyaltyPoints + (int)Math.Floor(total);
            c.LastOrderAtUtc = DateTime.UtcNow;
            _db.SaveChanges();
        }
        catch { }

        await Task.Run(() => _logger.LogInformation("Order confirmation queued for " + c.Email));

        Response.StatusCode = 200;
        return new
        {
            success = true,
            orderId = o.Id,
            status = o.Status,
            customer = c.Name,
            items = orderItems.Select(i => new { productId = i.ProductId, quantity = i.Quantity, unitPrice = i.UnitPrice, lineDiscount = i.LineDiscount, lineTotal = i.LineTotal }),
            subtotal = subtotal,
            discount = totalDisc,
            shipping = ship,
            tax = tax,
            total = total,
            message = "Order placed successfully"
        };
    }

    [HttpGet("{id}")]
    public object GetOrder(int id)
    {
        var o = _db.Orders.Include(x => x.Items).FirstOrDefault(x => x.Id == id);
        if (o == null)
        {
            Response.StatusCode = 404;
            return new { success = false, error = "Order not found" };
        }
        return new { success = true, order = o };
    }
}

public class OrderRequest
{
    public int CustomerId { get; set; }
    public List<OrderLine> Items { get; set; }
    public string CouponCode { get; set; }
    public string ShippingMethod { get; set; }
    public string Notes { get; set; }
}

public class OrderLine
{
    public int ProductId { get; set; }
    public int Quantity { get; set; }
}
