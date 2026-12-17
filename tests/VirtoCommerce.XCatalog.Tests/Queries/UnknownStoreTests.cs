using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GraphQL;
using GraphQL.Execution;
using GraphQL.Types;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using VirtoCommerce.CatalogModule.Core.Search;
using VirtoCommerce.CatalogModule.Core.Search.Sorting;
using VirtoCommerce.CatalogModule.Core.Services;
using VirtoCommerce.CoreModule.Core.Currency;
using VirtoCommerce.InventoryModule.Core.Model.Search;
using VirtoCommerce.InventoryModule.Core.Services;
using VirtoCommerce.Platform.Core.Caching;
using VirtoCommerce.Platform.Core.Modularity;
using VirtoCommerce.SearchModule.Core.Services;
using VirtoCommerce.StoreModule.Core.Model;
using VirtoCommerce.StoreModule.Core.Services;
using VirtoCommerce.Xapi.Core.Infrastructure;
using VirtoCommerce.Xapi.Core.Pipelines;
using VirtoCommerce.Xapi.Core.Security.Authorization;
using VirtoCommerce.XCatalog.Core.Authorization;
using VirtoCommerce.XCatalog.Core.Models;
using VirtoCommerce.XCatalog.Core.Queries;
using VirtoCommerce.XCatalog.Core.Services;
using VirtoCommerce.XCatalog.Data.Queries;
using Xunit;

namespace VirtoCommerce.XCatalog.Tests.Queries
{
    public class UnknownStoreTests
    {
        private const string UnknownStoreId = "unknown-store";

        private readonly Mock<IStoreService> _storeServiceMock = new();

        public UnknownStoreTests()
        {
            // GetByIdAsync is an extension over ICrudService.GetAsync, so the mock targets GetAsync.
            _storeServiceMock
                .Setup(x => x.GetAsync(It.IsAny<IList<string>>(), It.IsAny<string>(), It.IsAny<bool>()))
                .ReturnsAsync([]);
        }

        [Fact]
        public async Task SearchProductQueryBuilder_UnknownStore_AnonymousCaller_ThrowsAuthorizationError()
        {
            var services = new ServiceCollection();
            services.AddSingleton(Mock.Of<IMediator>());
            var sut = new TestSearchProductQueryBuilder(CreateAuthorizationService(), _storeServiceMock.Object, Mock.Of<ICurrencyService>());

            var act = () => sut.InvokeResolve(CreateContext(new ClaimsPrincipal(new ClaimsIdentity()), services.BuildServiceProvider()));

            await act.Should().ThrowAsync<AuthorizationError>();
        }

        [Fact]
        public async Task SearchProductQueryBuilder_UnknownStore_SignedInCaller_ReturnsEmptyResponse()
        {
            var emptyResponse = new SearchProductResponse { Results = [] };
            var mediatorMock = new Mock<IMediator>();
            mediatorMock
                .Setup(x => x.Send(It.IsAny<SearchProductQuery>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(emptyResponse);
            var services = new ServiceCollection();
            services.AddSingleton(mediatorMock.Object);
            var sut = new TestSearchProductQueryBuilder(CreateAuthorizationService(), _storeServiceMock.Object, Mock.Of<ICurrencyService>());
            var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user-id")], "Bearer"));

            var (_, response) = await sut.InvokeResolve(CreateContext(user, services.BuildServiceProvider()));

            response.Should().BeSameAs(emptyResponse);
        }

        [Fact]
        public async Task SearchProductQueryHandler_UnknownStore_ReturnsEmptyResponse()
        {
            var searchProviderMock = new Mock<ISearchProvider>(MockBehavior.Strict);
            var sut = new SearchProductQueryHandler(
                searchProviderMock.Object,
                Mock.Of<IXCatalogMapper>(),
                Mock.Of<IStoreCurrencyResolver>(),
                _storeServiceMock.Object,
                Mock.Of<IGenericPipelineLauncher>(),
                Mock.Of<IAggregationConverter>(),
                Mock.Of<ISearchPhraseParser>(),
                Mock.Of<IProductSortingService>(),
                Mock.Of<IPropertyService>(),
                Mock.Of<IRequestScopedCacheAccessor>());

            var response = await sut.Handle(new SearchProductQuery { StoreId = UnknownStoreId }, CancellationToken.None);

            response.Results.Should().BeNullOrEmpty();
            response.TotalCount.Should().Be(0);
            searchProviderMock.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task SearchProductQueryHandler_UnknownStore_ReturnsEmptyFacets()
        {
            var sut = CreateProductQueryHandler(new Mock<ISearchProvider>(MockBehavior.Strict).Object);

            var response = await sut.Handle(new SearchProductQuery { StoreId = UnknownStoreId }, CancellationToken.None);

            response.Facets.Should().NotBeNull().And.BeEmpty();
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public async Task SearchCategoryQueryHandler_BlankStoreId_ReturnsEmptyResponse(string storeId)
        {
            var searchProviderMock = new Mock<ISearchProvider>(MockBehavior.Strict);
            var sut = new SearchCategoryQueryHandler(
                searchProviderMock.Object,
                Mock.Of<IXCatalogMapper>(),
                Mock.Of<ISearchPhraseParser>(),
                _storeServiceMock.Object,
                Mock.Of<IGenericPipelineLauncher>(),
                Mock.Of<IMediator>(),
                Mock.Of<IPropertyService>());

            var response = await sut.Handle(new SearchCategoryQuery { StoreId = storeId }, CancellationToken.None);

            response.Results.Should().BeEmpty();
            response.TotalCount.Should().Be(0);
            searchProviderMock.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task SearchFulfillmentCentersQueryHandler_UnknownStore_ReturnsEmptyResultWithoutSearching()
        {
            var searchServiceMock = new Mock<IFulfillmentCenterSearchService>(MockBehavior.Strict);
            var sut = CreateFulfillmentCentersQueryHandler(searchServiceMock.Object);

            var result = await sut.Handle(new SearchFulfillmentCentersQuery { StoreId = UnknownStoreId }, CancellationToken.None);

            result.Results.Should().BeEmpty();
            result.TotalCount.Should().Be(0);
            searchServiceMock.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task SearchFulfillmentCentersQueryHandler_NoStoreId_SearchesWithoutCenterRestriction()
        {
            FulfillmentCenterSearchCriteria capturedCriteria = null;
            var searchServiceMock = new Mock<IFulfillmentCenterSearchService>();
            searchServiceMock
                .Setup(x => x.SearchAsync(It.IsAny<FulfillmentCenterSearchCriteria>(), It.IsAny<bool>()))
                .Callback<FulfillmentCenterSearchCriteria, bool>((criteria, _) => capturedCriteria = criteria)
                .ReturnsAsync(new FulfillmentCenterSearchResult());
            var sut = CreateFulfillmentCentersQueryHandler(searchServiceMock.Object);

            await sut.Handle(new SearchFulfillmentCentersQuery(), CancellationToken.None);

            capturedCriteria.Should().NotBeNull();
            capturedCriteria.ObjectIds.Should().BeNull();
        }

        private SearchProductQueryHandler CreateProductQueryHandler(ISearchProvider searchProvider)
        {
            return new SearchProductQueryHandler(
                searchProvider,
                Mock.Of<IXCatalogMapper>(),
                Mock.Of<IStoreCurrencyResolver>(),
                _storeServiceMock.Object,
                Mock.Of<IGenericPipelineLauncher>(),
                Mock.Of<IAggregationConverter>(),
                Mock.Of<ISearchPhraseParser>(),
                Mock.Of<IProductSortingService>(),
                Mock.Of<IPropertyService>(),
                Mock.Of<IRequestScopedCacheAccessor>());
        }

        private SearchFulfillmentCentersQueryHandler CreateFulfillmentCentersQueryHandler(IFulfillmentCenterSearchService searchService)
        {
            var optionalSearchService = new Mock<IOptionalDependency<IFulfillmentCenterSearchService>>();
            optionalSearchService.SetupGet(x => x.Value).Returns(searchService);

            return new SearchFulfillmentCentersQueryHandler(optionalSearchService.Object, _storeServiceMock.Object);
        }

        private static ResolveFieldContext<object> CreateContext(ClaimsPrincipal user, System.IServiceProvider requestServices)
        {
            return new ResolveFieldContext<object>
            {
                Arguments = new Dictionary<string, ArgumentValue>
                {
                    ["StoreId"] = new(UnknownStoreId, ArgumentSource.Literal),
                },
                UserContext = new GraphQLUserContext(user),
                RequestServices = requestServices,
            };
        }

        private static IAuthorizationService CreateAuthorizationService()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddAuthorization();
            services.AddSingleton<IAuthorizationHandler, CanAccessStoreAuthorizationHandler>();

            return services.BuildServiceProvider().GetRequiredService<IAuthorizationService>();
        }

        private sealed class TestSearchProductQueryBuilder(IAuthorizationService authorizationService, IStoreService storeService, ICurrencyService currencyService)
            : SearchProductQueryBuilder(authorizationService, storeService, currencyService)
        {
            public Task<(SearchProductQuery Request, SearchProductResponse Response)> InvokeResolve(IResolveFieldContext<object> context) => Resolve(context);
        }
    }
}
