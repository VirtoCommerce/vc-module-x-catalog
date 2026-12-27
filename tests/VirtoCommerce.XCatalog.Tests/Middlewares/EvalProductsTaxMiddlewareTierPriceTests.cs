using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using GraphQL;
using Moq;
using VirtoCommerce.CatalogModule.Core.Model;
using VirtoCommerce.CoreModule.Core.Common;
using VirtoCommerce.CoreModule.Core.Currency;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.Platform.Core.Settings;
using VirtoCommerce.Platform.Modules;
using VirtoCommerce.TaxModule.Core.Model;
using VirtoCommerce.TaxModule.Core.Model.Search;
using VirtoCommerce.TaxModule.Core.Services;
using VirtoCommerce.Xapi.Core.Models;
using VirtoCommerce.Xapi.Core.Pipelines;
using VirtoCommerce.Xapi.Core.Services;
using VirtoCommerce.XCatalog.Core.Models;
using VirtoCommerce.XCatalog.Core.Queries;
using VirtoCommerce.XCatalog.Core.Schemas;
using VirtoCommerce.XCatalog.Data.Middlewares;
using VirtoCommerce.XCatalog.Data.Services;
using Xunit;
using StoreSettings = VirtoCommerce.StoreModule.Core.ModuleConstants.Settings.General;

namespace VirtoCommerce.XCatalog.Tests.Middlewares
{
    public class EvalProductsTaxMiddlewareTierPriceTests
    {
        private const string _productId = "product";
        private const decimal _taxPercentRate = 0.21m;

        [Theory]
        [InlineData("Rounding001", 12.5549, 6.52, 1, 0, 7.89)]
        [InlineData("Rounding001", 12.5549, 6.37, 5, 0, 7.71)]
        [InlineData("Rounding005Up", 24.99, 8.01, 1, 0, 9.75)]
        [InlineData("Rounding005Up", 24.99, 8.01, 1, 0.10, 8.80)]
        public async Task Run_AbsoluteTaxRate_TierPriceWithTaxIsTierPricePlusTax(string roundingType, decimal list, decimal sale, long quantity, decimal promotion,
            decimal expectedPriceWithTax)
        {
            // Arrange
            var price = CreatePrice(roundingType, list, sale, quantity, promotion);

            // Act
            await RunMiddleware(price, line => new TaxRate { Line = line, Rate = line.Amount * _taxPercentRate });

            // Assert
            (await GetTierPriceWithTax(price)).Should().Be(expectedPriceWithTax);
            price.TaxPercentRate.Should().Be(_taxPercentRate);
        }

        [Fact]
        public async Task Run_PercentTaxRate_IsNotRecalculated()
        {
            // Arrange
            var price = CreatePrice("Rounding001", 20m, 10m, 1, 0m);

            // Act
            await RunMiddleware(price, line => new TaxRate { Line = line, Rate = 1m, PercentRate = _taxPercentRate });

            // Assert
            (await GetTierPriceWithTax(price)).Should().Be(12.10m);
        }

        [Fact]
        public async Task Run_ZeroPrice_TierPriceWithTaxIsZero()
        {
            // Arrange
            var price = CreatePrice("Rounding001", 0m, 0m, 1, 0m);

            // Act
            await RunMiddleware(price, line => new TaxRate { Line = line, Rate = line.Amount * _taxPercentRate });

            // Assert
            (await GetTierPriceWithTax(price)).Should().Be(0m);
        }

        private static async Task<decimal> GetTierPriceWithTax(ProductPrice price)
        {
            var field = new TierPriceType().Fields.First(x => x.Name.EqualsIgnoreCase("priceWithTax"));

            return ((Money)await field.Resolver.ResolveAsync(new ResolveFieldContext { Source = price.TierPrices[0] })).Amount;
        }

        private static ProductPrice CreatePrice(string roundingType, decimal list, decimal sale, long quantity, decimal promotion)
        {
            var currency = new Currency(Language.InvariantLanguage, "USD")
            {
                RoundingType = roundingType,
                RoundingPolicy = new DefaultMoneyRoundingPolicy(),
            };
            var price = new ProductPrice(currency)
            {
                ProductId = _productId,
                ListPrice = new Money(list, currency),
                SalePrice = new Money(sale, currency),
                DiscountAmount = new Money(list - sale + sale * promotion, currency),
            };
            var tierPrice = new TierPrice(price.ListPrice, price.SalePrice, quantity);
            tierPrice.DiscountAmount += sale * promotion;
            price.TierPrices.Add(tierPrice);

            return price;
        }

        private static Task RunMiddleware(ProductPrice price, Func<TaxLine, TaxRate> calculateRate)
        {
            var taxProvider = new Mock<TaxProvider>();
            taxProvider.Object.IsActive = true;
            taxProvider
                .Setup(x => x.CalculateRates(It.IsAny<TaxEvaluationContext>()))
                .Returns<TaxEvaluationContext>(context => context.Lines.Select(calculateRate));

            var searchService = new Mock<ITaxProviderSearchService>();
            searchService
                .Setup(x => x.SearchAsync(It.IsAny<TaxProviderSearchCriteria>(), It.IsAny<bool>()))
                .ReturnsAsync(new TaxProviderSearchResult { Results = [taxProvider.Object] });

            var serviceProvider = new Mock<IServiceProvider>();
            serviceProvider.Setup(x => x.GetService(typeof(ITaxProviderSearchService))).Returns(searchService.Object);

            var middleware = new EvalProductsTaxMiddleware(
                new XCatalogMapper(Mock.Of<IFacetMapper>()),
                new OptionalDependencyManager<ITaxProviderSearchService>(serviceProvider.Object),
                Mock.Of<IGenericPipelineLauncher>());

            var response = new SearchProductResponse
            {
                Query = new SearchProductQuery { CurrencyCode = "USD", IncludeFields = ["price"] },
                Results = [new ExpProduct { IndexedProduct = new CatalogProduct { Id = _productId }, AllPrices = new List<ProductPrice> { price } }],
                Store = new StoreModule.Core.Model.Store
                {
                    Settings = [new ObjectSettingEntry { Name = StoreSettings.TaxCalculationEnabled.Name, Value = true }],
                },
            };

            return middleware.Run(response, _ => Task.CompletedTask);
        }
    }
}
