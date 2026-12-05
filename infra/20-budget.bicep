// Step 21 of infra/deploy.md. A budget for the month on the subscription of Gatehouse, with three
// messages to a person: when what was spent passes four fifths of it, when it passes all of it,
// and when Azure reckons that the month will end above it.
//
// A budget tells. It stops nothing: a resource goes on, and it is billed. What stops the lab is
// the teardown of infra/deploy.md.
//
// The address the messages go to is given at the deploy. It is in no file.
//
// Microsoft Learn, Microsoft.Consumption budgets 2023-11-01 (read on 15 November 2026): a budget
// can be made on a subscription. Its start date must be the first day of a month. It has up to
// five notifications, and the threshold of one is a percent of the amount. On a subscription a
// notification needs at least one address or one action group.
//
// Deploy:
//   az deployment sub create --location canadacentral --template-file infra/20-budget.bicep \
//     -p startDate=$(date -u +%Y-%m-01T00:00:00Z) contactEmail=<the address>

targetScope = 'subscription'

@description('The name of the budget.')
param budgetName string = 'gatehouse-month'

@description('What a month may cost, in the currency the subscription is billed in. The plan of 1 November 2026 says 50.')
@minValue(1)
param amount int = 50

@description('The first day of the month the budget starts in, as 2026-11-01T00:00:00Z. Give the same day when the budget is deployed again.')
param startDate string

@description('The address the messages go to. It is given at the deploy and is in no file.')
@minLength(3)
param contactEmail string

// Whom each message goes to.
var told = [
  contactEmail
]

resource budget 'Microsoft.Consumption/budgets@2023-11-01' = {
  name: budgetName
  properties: {
    amount: amount
    category: 'Cost'
    timeGrain: 'Monthly'
    timePeriod: {
      startDate: startDate
    }
    notifications: {
      spentFourFifths: {
        enabled: true
        operator: 'GreaterThan'
        threshold: 80
        thresholdType: 'Actual'
        contactEmails: told
      }
      spentAll: {
        enabled: true
        operator: 'GreaterThan'
        threshold: 100
        thresholdType: 'Actual'
        contactEmails: told
      }
      willSpendAll: {
        enabled: true
        operator: 'GreaterThan'
        threshold: 100
        thresholdType: 'Forecasted'
        contactEmails: told
      }
    }
  }
}

output name string = budget.name
// The amount that was asked. Azure gives the amount of a budget back as a decimal number (50.0),
// and an output of type int that reads it back fails the deployment after the budget is made:
// seen in step 21 on 18 November 2026.
output amount int = amount
output messages int = length(items(budget.properties.notifications))
