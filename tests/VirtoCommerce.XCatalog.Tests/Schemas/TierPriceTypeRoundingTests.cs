using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using GraphQL;
using VirtoCommerce.CoreModule.Core.Common;
using VirtoCommerce.CoreModule.Core.Currency;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.TaxModule.Core.Model;
using VirtoCommerce.Xapi.Core.Models;
using VirtoCommerce.XCatalog.Core.Schemas;
using Xunit;

namespace VirtoCommerce.XCatalog.Tests.Schemas
{
    // VCST-7356: a tier price with tax follows the same rule as PriceType: tax on the rounded price
    public class TierPriceTypeRoundingTests
    {
        private readonly TierPriceType _tierPriceType = new();

        [Theory]
        [InlineData("Rounding001", 2, 12.5549, 6.52, 0, 0.21, 6.52, 7.89)]
        [InlineData("Rounding001", 2, 12.5549, 6.37, 0, 0.21, 6.37, 7.71)]
        [InlineData("Rounding001", 0, 10.50, 7.20, 0, 0.20, 7, 8)]
        [InlineData("Rounding005Up", 2, 24.99, 8.01, 0, 0.21, 8.05, 9.75)]
        [InlineData("Rounding005Up", 2, 24.99, 8.01, 0.10, 0.21, 7.25, 8.80)]
        [InlineData("Rounding005Up", 2, 24.99, 8.01, 0, 0, 8.05, 8.05)]
        public async Task PriceWithTax_TaxOnRoundedPrice(string roundingType, int decimalDigits, decimal list, decimal sale, decimal promotion, decimal tax,
            decimal expectedPrice, decimal expectedPriceWithTax)
        {
            // Arrange
            var tierPrice = CreateTierPrice(roundingType, decimalDigits, list, sale, promotion, tax);
            var context = new ResolveFieldContext { Source = tierPrice };

            // Act
            var price = (Money)await ResolveAsync("price", context);
            var priceWithTax = (Money)await ResolveAsync("priceWithTax", context);

            // Assert
            price.Amount.Should().Be(expectedPrice);
            priceWithTax.Amount.Should().Be(expectedPriceWithTax);
        }

        private async Task<object> ResolveAsync(string fieldName, ResolveFieldContext context)
        {
            return await _tierPriceType.Fields.First(x => x.Name.EqualsIgnoreCase(fieldName)).Resolver.ResolveAsync(context);
        }

        private static TierPrice CreateTierPrice(string roundingType, int decimalDigits, decimal list, decimal sale, decimal promotion, decimal tax)
        {
            var currency = new Currency(Language.InvariantLanguage, "TST")
            {
                DecimalDigits = decimalDigits,
                RoundingType = roundingType,
                MidpointRounding = "AwayFromZero",
                RoundingPolicy = new DefaultMoneyRoundingPolicy(),
                ExchangeRate = 1m,
            };
            var tierPrice = new TierPrice(new Money(list, currency), new Money(sale, currency), 1);
            tierPrice.DiscountAmount += sale * promotion;
            tierPrice.ApplyTaxRates([new TaxRate { Line = new TaxLine { Quantity = 1 }, PercentRate = tax }]);

            return tierPrice;
        }
    }
}
