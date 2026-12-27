using System;
using VirtoCommerce.CoreModule.Core.Currency;
using VirtoCommerce.Xapi.Core.Models;

namespace VirtoCommerce.XCatalog.Core.Extensions
{
    public static class ProductPriceExtensions
    {
        private const int DiscountPercentDecimalDigits = 4;

        /// <summary>
        /// The discount as the customer sees it: the displayed list price minus the displayed actual price.
        /// Each of the three amounts is rounded by the currency rounding policy on its own, so the exact discount
        /// rounded separately could break "list - discount = actual" on the storefront.
        /// </summary>
        public static Money GetDisplayDiscountAmount(this ProductPrice price)
        {
            ArgumentNullException.ThrowIfNull(price);

            return GetDisplayDifference(price.ListPrice, price.ActualPrice);
        }

        /// <summary>
        /// The discount with tax as the customer sees it: the displayed list price with tax minus the displayed actual price with tax.
        /// </summary>
        public static Money GetDisplayDiscountAmountWithTax(this ProductPrice price)
        {
            ArgumentNullException.ThrowIfNull(price);

            return GetDisplayDifference(price.GetDisplayListPriceWithTax(), price.GetDisplayActualPriceWithTax());
        }

        /// <summary>
        /// The list price with tax as the cart calculates it: tax on the list price rounded by the currency rounding policy.
        /// </summary>
        public static Money GetDisplayListPriceWithTax(this ProductPrice price)
        {
            ArgumentNullException.ThrowIfNull(price);

            return WithTax(price.ListPrice, price.TaxPercentRate);
        }

        /// <summary>
        /// The sale price with tax as the cart calculates it: tax on the sale price rounded by the currency rounding policy.
        /// </summary>
        public static Money GetDisplaySalePriceWithTax(this ProductPrice price)
        {
            ArgumentNullException.ThrowIfNull(price);

            return WithTax(price.SalePrice, price.TaxPercentRate);
        }

        /// <summary>
        /// The actual price with tax as the cart and the order calculate it: tax on the actual price rounded by the
        /// currency rounding policy, so the storefront shows the same price with tax as the cart line.
        /// </summary>
        public static Money GetDisplayActualPriceWithTax(this ProductPrice price)
        {
            ArgumentNullException.ThrowIfNull(price);

            return WithTax(price.ActualPrice, price.TaxPercentRate);
        }

        /// <summary>
        /// The tier price with tax, calculated the same way as <see cref="GetDisplayActualPriceWithTax(ProductPrice)"/>.
        /// </summary>
        public static Money GetDisplayActualPriceWithTax(this TierPrice tierPrice)
        {
            ArgumentNullException.ThrowIfNull(tierPrice);

            return WithTax(tierPrice.ActualPrice, tierPrice.TaxPercentRate);
        }

        /// <summary>
        /// The relative discount as the customer sees it: the displayed discount divided by the displayed list price,
        /// with the same precision as <see cref="ProductPrice.DiscountPercent"/>.
        /// </summary>
        public static decimal GetDisplayDiscountPercent(this ProductPrice price)
        {
            ArgumentNullException.ThrowIfNull(price);

            var listAmount = price.ListPrice.Amount;

            return listAmount > 0
                ? Math.Round(price.GetDisplayDiscountAmount().Amount / listAmount, DiscountPercentDecimalDigits, MidpointRounding.AwayFromZero)
                : 0;
        }

        private static Money WithTax(Money amount, decimal taxPercentRate)
        {
            return new Money(amount.Amount * (1 + taxPercentRate), amount.Currency);
        }

        private static Money GetDisplayDifference(Money list, Money actual)
        {
            return new Money(Math.Max(0, list.Amount - actual.Amount), list.Currency);
        }
    }
}
