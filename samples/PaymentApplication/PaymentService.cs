using Stripe;

namespace PaymentApplication;

public class PaymentService
{
    private readonly PaymentIntentService _intentService;

    public PaymentService()
    {
        _intentService = new PaymentIntentService();
    }

    public async Task<PaymentIntent> ProcessCheckoutAsync(long amountInCents, string currency)
    {
        var options = new PaymentIntentCreateOptions
        {
            Amount = amountInCents,
            Currency = currency,
            PaymentMethodTypes = new List<string> { "card" }
        };

        // Line 24: Direct call to PaymentIntentService.CreateAsync
        var intent = await _intentService.CreateAsync(options);
        return intent;
    }
}

public static class Program
{
    public static void Main()
    {
        Console.WriteLine("Payment Application Initialized.");
    }
}
