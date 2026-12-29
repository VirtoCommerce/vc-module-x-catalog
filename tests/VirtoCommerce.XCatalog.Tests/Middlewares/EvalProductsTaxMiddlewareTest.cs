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
using VirtoCommerce.XCatalog.Core.Extensions;
using VirtoCommerce.XCatalog.Core.Models;
using VirtoCommerce.XCatalog.Core.Queries;
using VirtoCommerce.XCatalog.Core.Schemas;
using VirtoCommerce.XCatalog.Core.Services;
using VirtoCommerce.XCatalog.Data.Middlewares;
using VirtoCommerce.XCatalog.Data.Services;
using Xunit;

namespace VirtoCommerce.XCatalog.Tests.Middlewares
{
    public class EvalProductsTaxMiddlewareTest
    {
        private const string _productId = "product";
        private const decimal _taxPercentRate = 0.21m;

        [Fact]
        public void EvalProductsTaxMiddleware_TaxNotCalculatedWithoutResponseGroup_Success()
        {
            // Arrange
            var mapperMock = new Mock<IXCatalogMapper>();
            var serviceProviderMock = new Mock<IServiceProvider>();
            var taxProviderSearchServiceMock = new Mock<ITaxProviderSearchService>();
            var taxProviderSearchServiceOptionalDependency = new OptionalDependencyManager<ITaxProviderSearchService>(serviceProviderMock.Object);
            var genericPipelineLauncherMock = new Mock<IGenericPipelineLauncher>();

            var evalProductsTaxMiddleware = new EvalProductsTaxMiddleware(mapperMock.Object, taxProviderSearchServiceOptionalDependency, genericPipelineLauncherMock.Object);

            serviceProviderMock.Setup(x => x.GetService(typeof(ITaxProviderSearchService))).Returns(taxProviderSearchServiceMock.Object);
            var response = new SearchProductResponse()
            {
                TotalCount = 1,
                Results = new List<ExpProduct>() { new ExpProduct() },
                Query = new SearchProductQuery() { CurrencyCode = "USD" }
            };

            //Act
            evalProductsTaxMiddleware.Run(response, resp => Task.CompletedTask);

            // Assert
            taxProviderSearchServiceMock
                .Verify(x => x.SearchAsync(It.IsAny<TaxProviderSearchCriteria>(), It.IsAny<bool>()), Times.Never);
        }

        [Fact]
        public void EvalProductsTaxMiddleware_TaxNotCalculatedWithoutTaxProvider_Success()
        {
            // Arrange
            var mapperMock = new Mock<IXCatalogMapper>();
            var serviceProviderMock = new Mock<IServiceProvider>();
            var taxProviderSearchServiceMock = new Mock<ITaxProviderSearchService>();
            var taxProviderSearchServiceOptionalDependency = new OptionalDependencyManager<ITaxProviderSearchService>(serviceProviderMock.Object);

            serviceProviderMock.Setup(x => x.GetService(typeof(ITaxProviderSearchService))).Returns(taxProviderSearchServiceMock.Object);
            taxProviderSearchServiceMock
                .Setup(x => x.SearchAsync(It.IsAny<TaxProviderSearchCriteria>(), It.IsAny<bool>()))
                .ReturnsAsync(() => new TaxProviderSearchResult()
                {
                    TotalCount = 0,
                    Results = new List<TaxProvider>()
                });
            var genericPipelineLauncherMock = new Mock<IGenericPipelineLauncher>();

            var evalProductsTaxMiddleware = new EvalProductsTaxMiddleware(mapperMock.Object, taxProviderSearchServiceOptionalDependency, genericPipelineLauncherMock.Object);

            var response = new SearchProductResponse()
            {
                TotalCount = 1,
                Results = new List<ExpProduct>() { new ExpProduct() },
                Query = new SearchProductQuery()
                {
                    CurrencyCode = "USD",
                    IncludeFields = new List<string>() { "price" }  //ResponseGroup.LoadPrices
                },
                Store = GetStore(),
            };

            //Act
            Action action = () => evalProductsTaxMiddleware.Run(response, resp => Task.CompletedTask);

            // Assert
            action.Should().NotThrow();
            taxProviderSearchServiceMock
                .Verify(x => x.SearchAsync(It.IsAny<TaxProviderSearchCriteria>(), It.IsAny<bool>()), Times.Once);
        }

        [Fact]
        public void EvalProductsTaxMiddleware_TaxRatesCalculated_Success()
        {
            // Arrange
            var taxProviderMock = new Mock<TaxProvider>();
            taxProviderMock.Object.IsActive = true;

            var mapperMock = new Mock<IXCatalogMapper>();
            var serviceProviderMock = new Mock<IServiceProvider>();
            var taxProviderSearchServiceMock = new Mock<ITaxProviderSearchService>();
            var taxProviderSearchServiceOptionalDependency = new OptionalDependencyManager<ITaxProviderSearchService>(serviceProviderMock.Object);

            serviceProviderMock.Setup(x => x.GetService(typeof(ITaxProviderSearchService))).Returns(taxProviderSearchServiceMock.Object);
            taxProviderSearchServiceMock
                .Setup(x => x.SearchAsync(It.IsAny<TaxProviderSearchCriteria>(), It.IsAny<bool>()))
                .ReturnsAsync(() => new TaxProviderSearchResult()
                {
                    TotalCount = 1,
                    Results = new List<TaxProvider>() { taxProviderMock.Object }
                });
            var genericPipelineLauncherMock = new Mock<IGenericPipelineLauncher>();

            var evalProductsTaxMiddleware = new EvalProductsTaxMiddleware(mapperMock.Object, taxProviderSearchServiceOptionalDependency, genericPipelineLauncherMock.Object);

            var response = new SearchProductResponse()
            {
                TotalCount = 1,
                Results = new List<ExpProduct>()
                {
                    new ExpProduct()
                },
                Query = new SearchProductQuery()
                {
                    CurrencyCode = "USD",
                    IncludeFields = new List<string>() { "price" }  //ResponseGroup.LoadPrices
                },
                Store = GetStore(),
            };

            //Act
            Action action = () => evalProductsTaxMiddleware.Run(response, resp => Task.CompletedTask);

            // Assert
            action.Should().NotThrow();
            taxProviderSearchServiceMock
                .Verify(x => x.SearchAsync(It.IsAny<TaxProviderSearchCriteria>(), It.IsAny<bool>()), Times.Once);
            taxProviderMock.Verify(x => x.CalculateRates(It.IsAny<TaxEvaluationContext>()), Times.Once);
        }

        [Fact]
        public void EvalProductsTaxMiddleware_TaxesApply_Success()
        {
            // Arrange
            var currency = new Currency(Language.InvariantLanguage, "USD")
            {
                RoundingPolicy = new DefaultMoneyRoundingPolicy()
            };

            var productPrice = new Mock<ProductPrice>(currency).Object;
            productPrice.TaxPercentRate = 0;
            productPrice.ListPrice = new Money(100m, currency);
            productPrice.DiscountAmount = new Money(0m, currency);
            productPrice.ProductId = "someId";

            var taxProviderMock = new Mock<TaxProvider>();
            taxProviderMock.Object.IsActive = true;

            taxProviderMock.Setup(x => x.CalculateRates(It.IsAny<TaxEvaluationContext>()))
                .Returns(() => new List<TaxRate>() { new TaxRate() { Currency = "USD", Rate = 50, Line = new TaxLine() { Id = "someId", Quantity = 0 } } });

            var mapperMock = new Mock<IXCatalogMapper>();
            var serviceProviderMock = new Mock<IServiceProvider>();
            var taxProviderSearchServiceMock = new Mock<ITaxProviderSearchService>();
            var taxProviderSearchServiceOptionalDependency = new OptionalDependencyManager<ITaxProviderSearchService>(serviceProviderMock.Object);

            serviceProviderMock.Setup(x => x.GetService(typeof(ITaxProviderSearchService))).Returns(taxProviderSearchServiceMock.Object);
            taxProviderSearchServiceMock
                .Setup(x => x.SearchAsync(It.IsAny<TaxProviderSearchCriteria>(), It.IsAny<bool>()))
                .ReturnsAsync(() => new TaxProviderSearchResult()
                {
                    TotalCount = 0,
                    Results = new List<TaxProvider>() { taxProviderMock.Object }
                });
            var genericPipelineLauncherMock = new Mock<IGenericPipelineLauncher>();

            var evalProductsTaxMiddleware = new EvalProductsTaxMiddleware(mapperMock.Object, taxProviderSearchServiceOptionalDependency, genericPipelineLauncherMock.Object);

            var response = new SearchProductResponse()
            {
                TotalCount = 1,
                Results = new List<ExpProduct>()  {
                    new ExpProduct()
                    {

                        AllPrices = new List<ProductPrice>()
                        {
                            productPrice
                        }

                    }
                },
                Query = new SearchProductQuery() { CurrencyCode = "USD", IncludeFields = new List<string>() { "price" } },
                Store = GetStore(),
            };

            //Act
            Action action = () => evalProductsTaxMiddleware.Run(response, resp => Task.CompletedTask);

            // Assert
            action.Should().NotThrow();
            taxProviderSearchServiceMock
                .Verify(x => x.SearchAsync(It.IsAny<TaxProviderSearchCriteria>(), It.IsAny<bool>()), Times.Once);
            taxProviderMock.Verify(x => x.CalculateRates(It.IsAny<TaxEvaluationContext>()), Times.Once);
            productPrice.TaxPercentRate.Should().Be(0.5m);
        }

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

        // AvaTax returns the tax rounded to cents
        [Theory]
        [InlineData(2.25, 1.61, 0.0825, 1.74)]
        [InlineData(5.36, 3.83, 0.0825, 4.15)]
        [InlineData(77.36, 55.26, 0.21, 66.86)]
        public async Task Run_TaxRoundedByProvider_TierPriceWithTaxEqualsActualWithTax(decimal list, decimal sale, decimal taxPercentRate, decimal expectedPriceWithTax)
        {
            // Arrange
            var price = CreatePrice("Rounding001", list, sale, 1, 0m);

            // Act
            await RunMiddleware(price, line => new TaxRate { Line = line, Rate = Math.Round(line.Amount * taxPercentRate, 2, MidpointRounding.AwayFromZero) });

            // Assert
            (await GetTierPriceWithTax(price)).Should().Be(expectedPriceWithTax);
            price.GetDisplayActualPriceWithTax().Amount.Should().Be(expectedPriceWithTax);
        }

        // The mapper returns a price per currency, and the tiers of these prices share the product id and quantity
        [Fact]
        public async Task Run_SeveralPricesWithAbsoluteTaxRate_EachTierPriceIncludesItsOwnTax()
        {
            // Arrange
            var firstPrice = CreatePrice("Rounding001", 20m, 10m, 1, 0m);
            var secondPrice = CreatePrice("Rounding001", 200m, 150m, 1, 0m);

            // Act
            await RunMiddleware([firstPrice, secondPrice], line => new TaxRate { Line = line, Rate = line.Amount * _taxPercentRate });

            // Assert
            (await GetTierPriceWithTax(firstPrice)).Should().Be(12.10m);
            (await GetTierPriceWithTax(secondPrice)).Should().Be(181.50m);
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
            return RunMiddleware([price], calculateRate);
        }

        private static Task RunMiddleware(List<ProductPrice> prices, Func<TaxLine, TaxRate> calculateRate)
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
                Results = [new ExpProduct { IndexedProduct = new CatalogProduct { Id = _productId }, AllPrices = prices }],
                Store = GetStore(),
            };

            return middleware.Run(response, _ => Task.CompletedTask);
        }

        private static StoreModule.Core.Model.Store GetStore()
        {
            return new StoreModule.Core.Model.Store
            {
                Settings = new List<ObjectSettingEntry>()
                {
                    new ObjectSettingEntry
                    {
                        Name = StoreModule.Core.ModuleConstants.Settings.General.TaxCalculationEnabled.Name,
                        Value = true,
                    }
                }
            };
        }
    }
}
