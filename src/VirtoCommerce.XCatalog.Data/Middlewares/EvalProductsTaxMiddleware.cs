using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using PipelineNet.Middleware;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.Platform.Core.Modularity;
using VirtoCommerce.Platform.Core.Settings;
using VirtoCommerce.TaxModule.Core.Model;
using VirtoCommerce.TaxModule.Core.Model.Search;
using VirtoCommerce.TaxModule.Core.Services;
using VirtoCommerce.Xapi.Core.Pipelines;
using VirtoCommerce.XCatalog.Core.Models;
using VirtoCommerce.XCatalog.Core.Services;
using StoreSetting = VirtoCommerce.StoreModule.Core.ModuleConstants.Settings.General;

namespace VirtoCommerce.XCatalog.Data.Middlewares
{
    public class EvalProductsTaxMiddleware : IAsyncMiddleware<SearchProductResponse>
    {
        private const int _taxPercentRateDecimalDigits = 4;

        private readonly IXCatalogMapper _mapper;
        private readonly IOptionalDependency<ITaxProviderSearchService> _taxProviderSearchService;
        private readonly IGenericPipelineLauncher _pipeline;

        public EvalProductsTaxMiddleware(
            IXCatalogMapper mapper,
            IOptionalDependency<ITaxProviderSearchService> taxProviderSearchService,
            IGenericPipelineLauncher pipeline)
        {
            _mapper = mapper;
            _taxProviderSearchService = taxProviderSearchService;
            _pipeline = pipeline;
        }

        public Task Run(SearchProductResponse parameter, Func<SearchProductResponse, Task> next)
        {
            ArgumentNullException.ThrowIfNull(parameter);

            if (parameter.Query == null)
            {
                throw new OperationCanceledException("Query must be set");
            }

            return RunInternal(parameter, next);
        }

        private async Task RunInternal(SearchProductResponse parameter, Func<SearchProductResponse, Task> next)
        {
            var query = parameter.Query;
            // If tax evaluation requested
            var responseGroup = EnumUtility.SafeParse(query.GetResponseGroup(), ExpProductResponseGroup.None);
            if (_taxProviderSearchService.HasValue &&
                responseGroup.HasFlag(ExpProductResponseGroup.LoadPrices) &&
                parameter.Store?.Settings?.GetValue<bool>(StoreSetting.TaxCalculationEnabled) == true)
            {
                //Evaluate taxes
                var taxProviderSearchCriteria = AbstractTypeFactory<TaxProviderSearchCriteria>.TryCreateInstance();
                taxProviderSearchCriteria.StoreIds = [query.StoreId];
                var storeTaxProviders = await _taxProviderSearchService.Value.SearchAsync(taxProviderSearchCriteria);

                var activeTaxProvider = storeTaxProviders.Results.FirstOrDefault(x => x.IsActive);
                if (activeTaxProvider != null)
                {
                    var taxEvalContext = AbstractTypeFactory<TaxEvaluationContext>.TryCreateInstance();
                    taxEvalContext.Currency = query.CurrencyCode;
                    taxEvalContext.StoreId = query.StoreId;
                    taxEvalContext.CustomerId = query.UserId;

                    await _pipeline.Execute(taxEvalContext);

                    taxEvalContext.Lines = parameter.Results.SelectMany(x => _mapper.ToTaxLines(x)).ToList();

                    var taxRates = activeTaxProvider.CalculateRates(taxEvalContext).ToList();

                    if (taxRates.Count > 0)
                    {
                        SetPercentRates(taxRates);
                        parameter.Results.Apply(x => x.AllPrices.Apply(p => p.ApplyTaxRates(taxRates)));
                    }
                }
            }

            await next(parameter);
        }

        // A tier takes the first rate with its product id and quantity, which can belong to another price of the product
        // (another currency), so the percent is taken from the amount of the taxed line, not from the tier price
        private static void SetPercentRates(IEnumerable<TaxRate> taxRates)
        {
            foreach (var taxRate in taxRates.Where(x => x.PercentRate == 0 && x.Line is { Quantity: > 0, Amount: > 0 }))
            {
                taxRate.PercentRate = Math.Round(taxRate.Rate / taxRate.Line.Amount, _taxPercentRateDecimalDigits, MidpointRounding.AwayFromZero);
            }
        }
    }
}
