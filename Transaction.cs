using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace FinancialApplication
{
    public class Transaction
    {
        public string transactionName { get; set;}
        public string transactionCategory { get; set;}
        public decimal transactionAmount { get; set;}
        public DateTime date { get; set;}

        // Filled in when this transaction is the payment of an invoice
        public string invoiceNumber { get; set;} = "";

        // These are only used by the transaction list in the UI
        [JsonIgnore]
        public string initials
        {
            get
            {
                var words = (transactionName ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
                return string.Concat(words.Take(2).Select(word => char.ToUpper(word[0])));
            }
        }
        [JsonIgnore]
        public bool isIncome => transactionAmount >= 0;
        [JsonIgnore]
        public string amountText => $"{(isIncome ? "+" : "-")}{Math.Abs(transactionAmount):C}";
    }
}