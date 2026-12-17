using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GraphQL;
using GraphQL.Builders;
using GraphQL.DataLoader;
using GraphQL.Resolvers;
using GraphQL.Types;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using VirtoCommerce.CatalogModule.Core.Model;
using VirtoCommerce.CoreModule.Core.Currency;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.StoreModule.Core.Model;
using VirtoCommerce.StoreModule.Core.Services;
using VirtoCommerce.Xapi.Core.Extensions;
using VirtoCommerce.Xapi.Core.Helpers;
using VirtoCommerce.Xapi.Core.Infrastructure;
using VirtoCommerce.Xapi.Core.Security.Authorization;
using VirtoCommerce.XCatalog.Core.Authorization;
using VirtoCommerce.XCatalog.Core.Extensions;
using VirtoCommerce.XCatalog.Core.Models;
using VirtoCommerce.XCatalog.Core.Queries;
using VirtoCommerce.XCatalog.Core.Schemas;
using static VirtoCommerce.Xapi.Core.ModuleConstants;
using PropertyType = VirtoCommerce.XCatalog.Core.Schemas.PropertyType;

namespace VirtoCommerce.XCatalog.Data.Schemas
{
    public class DigitalCatalogSchema : ISchemaBuilder
    {
        private readonly IDataLoaderContextAccessor _dataLoader;
        private readonly ICurrencyService _currencyService;
        private readonly IStoreService _storeService;
        private readonly IAuthorizationService _authorizationService;

        public DigitalCatalogSchema(
            IDataLoaderContextAccessor dataLoader,
            ICurrencyService currencyService,
            IStoreService storeService,
            IAuthorizationService authorizationService)
        {
            _dataLoader = dataLoader;
            _currencyService = currencyService;
            _storeService = storeService;
            _authorizationService = authorizationService;
        }

        [Obsolete("Use the constructor without IMediator. The mediator is resolved from context.RequestServices per request.", DiagnosticId = "VC0015", UrlFormat = "https://docs.virtocommerce.org/products/products-virto3-versions")]
        public DigitalCatalogSchema(IMediator mediator, IDataLoaderContextAccessor dataLoader, ICurrencyService currencyService, IStoreService storeService, IAuthorizationService authorizationService)
            : this(dataLoader, currencyService, storeService, authorizationService)
        {
        }

        /// <summary>
        /// XDigitalCatalog schema builder
        /// </summary>
        /// <remarks>
        /// IMPORTANT!
        /// We can't use the fluent syntax for new types registration provided by GraphQL.NET here,
        /// because we have the strict requirement for underlying types extensions and must use
        /// GraphTypeExtenstionHelper to resolve the effective type on execution time
        /// </remarks>
        public void Build(ISchema schema)
        {
            var productField = new FieldType
            {
                Name = "product",
                Arguments = new QueryArguments(
                    new QueryArgument<NonNullGraphType<StringGraphType>> { Name = "id", Description = "id of the product" },
                    new QueryArgument<NonNullGraphType<StringGraphType>> { Name = "storeId", Description = "Store Id" },
                    new QueryArgument<StringGraphType> { Name = "userId", Description = "User Id" },
                    new QueryArgument<StringGraphType> { Name = "currencyCode", Description = "Currency code (\"USD\")" },
                    new QueryArgument<StringGraphType> { Name = "cultureName", Description = "Culture name (\"en-US\")" },
                    new QueryArgument<StringGraphType> { Name = "previousOutline", Description = "Previous outline" },
                    new QueryArgument<StringGraphType> { Name = "custom", Description = "Can be used for custom query parameters" }
                ),
                Type = GraphTypeExtensionHelper.GetActualType<ProductType>(),
                Resolver = new FuncFieldResolver<object, IDataLoaderResult<ExpProduct>>(async context =>
                {
                    //PT-1606:  Need to check that there is no any alternative way to access to the original request arguments in sub selection
                    context.CopyArgumentsToUserContext();

                    var store = await _storeService.GetByIdAsync(context.GetArgument<string>("storeId"));
                    context.UserContext["store"] = store;

                    // Authorize access to the store
                    await AuthorizeAsync(context, store);

                    //Store all currencies in the user context for future resolve in the schema types
                    var allCurrencies = await _currencyService.GetAllCurrenciesAsync();
                    var cultureName = context.GetArgument<string>("cultureName");
                    context.SetCurrencies(allCurrencies, cultureName);

                    var loader = _dataLoader.Context.GetOrAddBatchLoader<string, ExpProduct>("productsLoader", ids => LoadProductsAsync(ids, context));
                    return loader.LoadAsync(context.GetArgument<string>("id"));
                })
            };
            schema.Query.AddField(productField);

            var categoryField = new FieldType
            {
                Name = "category",
                Arguments = new QueryArguments(
                    new QueryArgument<NonNullGraphType<StringGraphType>> { Name = "id", Description = "id of the category" },
                    new QueryArgument<NonNullGraphType<StringGraphType>> { Name = "storeId", Description = "Store Id" },
                    new QueryArgument<StringGraphType> { Name = "userId", Description = "User Id" },
                    new QueryArgument<StringGraphType> { Name = "currencyCode", Description = "Currency code (\"USD\")" },
                    new QueryArgument<StringGraphType> { Name = "cultureName", Description = "Culture name (\"en-US\")" },
                    new QueryArgument<StringGraphType> { Name = "previousOutline", Description = "Previous outline" }
                ),
                Type = GraphTypeExtensionHelper.GetActualType<CategoryType>(),
                Resolver = new FuncFieldResolver<ExpCategory, IDataLoaderResult<ExpCategory>>(async context =>
               {
                   //PT-1606:  Need to check that there is no any alternative way to access to the original request arguments in sub selection
                   context.CopyArgumentsToUserContext();

                   var store = await _storeService.GetByIdAsync(context.GetArgument<string>("storeId"));
                   context.UserContext["store"] = store;

                   // Authorize access to the store
                   await AuthorizeAsync(context, store);

                   var loader = _dataLoader.Context.GetOrAddBatchLoader<string, ExpCategory>("categoriesLoader", ids => LoadCategoriesAsync(ids, context));
                   return loader.LoadAsync(context.GetArgument<string>("id"));
               })
            };
            schema.Query.AddField(categoryField);

            var categoriesConnectionBuilder = GraphTypeExtensionHelper.CreateConnection<CategoryType, object>("categories")
                .Argument<NonNullGraphType<StringGraphType>>("storeId", "The store id where category are searched")
                .Argument<StringGraphType>("userId", "The customer id for search result impersonation")
                .Argument<StringGraphType>("currencyCode", "The currency for which all prices data will be returned")
                .Argument<StringGraphType>("cultureName", "The language for which all localized category data will be returned")
                .Argument<StringGraphType>("previousOutline", "Previous outline")
                .Argument<StringGraphType>("query", "The query parameter performs the full-text search")
                .Argument<StringGraphType>("filter", "This parameter applies a filter to the query results")
                .Argument<BooleanGraphType>("fuzzy", "When the fuzzy query parameter is set to true the search endpoint will also return categories that contain slight differences to the search text.")
                .Argument<IntGraphType>("fuzzyLevel", "The fuzziness level is quantified in terms of the Damerau-Levenshtein distance, this distance being the number of operations needed to transform one word into another.")
                .Argument<StringGraphType>("facet", "Facets calculate statistical counts to aid in faceted navigation.")
                .Argument<StringGraphType>("sort", "The sort expression")
                .Argument<ListGraphType<StringGraphType>>("categoryIds", "Category Ids")
                .PageSize(Connections.DefaultPageSize);

            categoriesConnectionBuilder.ResolveAsync(async context =>
            {
                //PT-1606:  Need to check that there is no any alternative way to access to the original request arguments in sub selection
                context.CopyArgumentsToUserContext();

                var store = await _storeService.GetByIdAsync(context.GetArgument<string>("storeId"));
                context.UserContext["store"] = store;

                // Authorize access to the store
                await AuthorizeAsync(context, store);

                return await ResolveCategoriesConnectionAsync(context);
            });

            schema.Query.AddField(categoriesConnectionBuilder.FieldType);

            var propertiesConnectionBuilder = GraphTypeExtensionHelper.CreateConnection<PropertyType, object>("properties")
                .Argument<NonNullGraphType<StringGraphType>>("storeId", "The store id to get associated catalog")
                .Argument<ListGraphType<PropertyTypeEnum>>("types", "The owner types (Catalog, Category, Product, Variation)")
                .Argument<StringGraphType>("filter", "This parameter applies a filter to the query results")
                .Argument<StringGraphType>("cultureName", "The language for which all localized property dictionary items will be returned")
                .PageSize(Connections.DefaultPageSize);

            propertiesConnectionBuilder.ResolveAsync(async context =>
            {
                //PT-1606:  Need to check that there is no any alternative way to access to the original request arguments in sub selection
                context.CopyArgumentsToUserContext();

                var store = await _storeService.GetByIdAsync(context.GetArgument<string>("storeId"));
                // Authorize access to the store
                await AuthorizeAsync(context, store);

                if (store is null)
                {
                    // Must not fall through: a null catalog id drops the catalog filter and lists every catalog's properties.
                    return new PagedConnection<Property>([], 0, context.First ?? context.PageSize ?? Connections.DefaultPageSize, 0);
                }

                context.UserContext["catalog"] = store.Catalog;

                return await ResolvePropertiesConnectionAsync(context, store.Catalog);
            });

            schema.Query.AddField(propertiesConnectionBuilder.FieldType);

            var propertyField = new FieldType
            {
                Name = "property",
                Arguments = new QueryArguments(
                    new QueryArgument<NonNullGraphType<StringGraphType>> { Name = "id", Description = "id of the property" },
                    new QueryArgument<StringGraphType> { Name = "cultureName", Description = "The language for which all localized property dictionary items will be returned" }
                ),
                Type = GraphTypeExtensionHelper.GetActualType<PropertyType>(),
                Resolver = new FuncFieldResolver<PropertyType, IDataLoaderResult<Property>>(async context =>
                {
                    //PT-1606:  Need to check that there is no any alternative way to access to the original request arguments in sub selection
                    context.CopyArgumentsToUserContext();
                    var loader = _dataLoader.Context.GetOrAddBatchLoader<string, Property>("propertiesLoader", ids => LoadPropertiesAsync(ids, context));
                    var result = loader.LoadAsync(context.GetArgument<string>("id"));

                    return await Task.FromResult(result);
                })
            };
            schema.Query.AddField(propertyField);
        }

        private static async Task<IDictionary<string, ExpProduct>> LoadProductsAsync(IEnumerable<string> ids, IResolveFieldContext context)
        {
            var query = context.GetCatalogQuery<LoadProductsQuery>();
            query.ObjectIds = ids.ToArray();
            query.IncludeFields = context.SubFields.Values.GetAllNodesPaths(context).ToArray();

            var response = await context.GetMediator().Send(query);

            return response.Products.ToDictionary(x => x.Id);
        }

        private static async Task<IDictionary<string, ExpCategory>> LoadCategoriesAsync(IEnumerable<string> ids, IResolveFieldContext context)
        {
            var query = context.GetCatalogQuery<LoadCategoryQuery>();
            query.ObjectIds = ids.ToArray();
            query.IncludeFields = context.SubFields.Values.GetAllNodesPaths(context).ToArray();

            var response = await context.GetMediator().Send(query);

            return response.Categories.ToDictionary(x => x.Id);
        }

        protected virtual async Task<IDictionary<string, Property>> LoadPropertiesAsync(IEnumerable<string> ids, IResolveFieldContext context)
        {
            var result = await context.GetMediator().Send(new LoadPropertiesQuery { Ids = ids });

            return result.Properties;
        }

        private static async Task<object> ResolveCategoriesConnectionAsync(IResolveConnectionContext<object> context)
        {
            var first = context.First;
            var skip = Convert.ToInt32(context.After ?? 0.ToString());
            var includeFields = context.SubFields.Values.GetAllNodesPaths(context).Select(x => x.Replace("items.", "")).ToArray();

            var query = context.GetCatalogQuery<SearchCategoryQuery>();

            var categoryIds = context.GetArgument<List<string>>("categoryIds");
            query.IncludeFields = includeFields;

            if (categoryIds.IsNullOrEmpty())
            {
                query.Skip = skip;
                query.Take = first ?? context.PageSize ?? Connections.DefaultPageSize;
                query.Query = context.GetArgument<string>("query");
                query.Filter = context.GetArgument<string>("filter");
                query.Facet = context.GetArgument<string>("facet");
                query.Fuzzy = context.GetArgument<bool>("fuzzy");
                query.FuzzyLevel = context.GetArgument<int?>("fuzzyLevel");
                query.Sort = context.GetArgument<string>("sort");
            }
            else
            {
                query.ObjectIds = categoryIds.ToArray();
                query.Take = categoryIds.Count;
            }

            var response = await context.GetMediator().Send(query);

            return new PagedConnection<ExpCategory>(response.Results, query.Skip, query.Take, response.TotalCount);
        }

        private static async Task<object> ResolvePropertiesConnectionAsync(IResolveConnectionContext<object> context, string catalogId)
        {
            var first = context.First;

            var skip = Convert.ToInt32(context.After ?? 0.ToString());

            var query = new SearchPropertiesQuery
            {
                Skip = skip,
                Take = first ?? context.PageSize ?? Connections.DefaultPageSize,

                CatalogId = catalogId,
                Types = context.GetArgument<object[]>("types"),
                Filter = context.GetArgument<string>("filter")
            };

            var response = await context.GetMediator().Send(query);

            return new PagedConnection<Property>(response.Result.Results, query.Skip, query.Take, response.Result.TotalCount);
        }

        private async Task AuthorizeAsync(IResolveFieldContext context, Store store)
        {
            var authorizationResult = await _authorizationService.AuthorizeAsync(context.GetCurrentPrincipal(), store, new CanAccessStoreAuthorizationRequirement());

            if (!authorizationResult.Succeeded)
            {
                throw AuthorizationError.AnonymousAccessDenied();
            }
        }
    }
}
