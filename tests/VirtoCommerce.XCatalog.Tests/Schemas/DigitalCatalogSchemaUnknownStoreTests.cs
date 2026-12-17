using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using GraphQL;
using GraphQL.DataLoader;
using GraphQL.Execution;
using GraphQL.Types;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using VirtoCommerce.CoreModule.Core.Currency;
using VirtoCommerce.StoreModule.Core.Model;
using VirtoCommerce.StoreModule.Core.Services;
using VirtoCommerce.Xapi.Core.Infrastructure;
using VirtoCommerce.Xapi.Core.Security.Authorization;
using VirtoCommerce.XCatalog.Core.Authorization;
using VirtoCommerce.XCatalog.Core.Queries;
using VirtoCommerce.XCatalog.Data.Schemas;
using Xunit;

namespace VirtoCommerce.XCatalog.Tests.Schemas
{
    public class DigitalCatalogSchemaUnknownStoreTests
    {
        private const string UnknownStoreId = "unknown-store";

        private readonly Mock<IMediator> _mediatorMock = new();
        private readonly FieldType _propertiesField;

        public DigitalCatalogSchemaUnknownStoreTests()
        {
            var storeServiceMock = new Mock<IStoreService>();
            storeServiceMock
                .Setup(x => x.GetAsync(It.IsAny<IList<string>>(), It.IsAny<string>(), It.IsAny<bool>()))
                .ReturnsAsync([]);

            var authorizationServices = new ServiceCollection();
            authorizationServices.AddLogging();
            authorizationServices.AddAuthorization();
            authorizationServices.AddSingleton<IAuthorizationHandler, CanAccessStoreAuthorizationHandler>();
            var authorizationService = authorizationServices.BuildServiceProvider().GetRequiredService<IAuthorizationService>();

            var schema = new Schema { Query = new ObjectGraphType { Name = "Query" } };
            new DigitalCatalogSchema(Mock.Of<IDataLoaderContextAccessor>(), Mock.Of<ICurrencyService>(), storeServiceMock.Object, authorizationService).Build(schema);

            _propertiesField = schema.Query.Fields.Single(x => x.Name == "properties");
        }

        // A missing catalog id makes the property search apply no catalog filter, so a lookup that merely
        // tolerates the null store would return the properties of every catalog.
        [Fact]
        public async Task Properties_UnknownStore_SignedInCaller_DoesNotSearchProperties()
        {
            var user = new ClaimsPrincipal(new ClaimsIdentity("test"));

            var result = await Resolve(user);

            _mediatorMock.Verify(x => x.Send(It.IsAny<SearchPropertiesQuery>(), It.IsAny<CancellationToken>()), Times.Never);
            result.Should().NotBeNull();
        }

        [Fact]
        public async Task Properties_UnknownStore_AnonymousCaller_ThrowsAuthorizationError()
        {
            var user = new ClaimsPrincipal(new ClaimsIdentity());

            var act = () => Resolve(user);

            await act.Should().ThrowAsync<AuthorizationError>();
            _mediatorMock.Verify(x => x.Send(It.IsAny<SearchPropertiesQuery>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        private async Task<object> Resolve(ClaimsPrincipal user)
        {
            var services = new ServiceCollection();
            services.AddSingleton(_mediatorMock.Object);

            var context = new ResolveFieldContext
            {
                Arguments = new Dictionary<string, ArgumentValue>
                {
                    ["storeId"] = new(UnknownStoreId, ArgumentSource.Literal),
                },
                UserContext = new GraphQLUserContext(user),
                RequestServices = services.BuildServiceProvider(),
            };

            return await _propertiesField.Resolver.ResolveAsync(context);
        }
    }
}
