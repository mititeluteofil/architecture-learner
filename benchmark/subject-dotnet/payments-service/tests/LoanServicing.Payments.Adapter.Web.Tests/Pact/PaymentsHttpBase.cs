using LoanServicing.Payments.Application.Port.In;
using LoanServicing.Payments.Domain.Error;
using NSubstitute;

namespace LoanServicing.Payments.Adapter.Web.Tests.Pact;

/// <summary>
/// Base of the pact provider test: the real controller, mapper, handler and JSON configuration on Kestrel, with the
/// two use cases answering like the real services do for these inputs. The stubs do not depend on provider states.
/// </summary>
public abstract class PaymentsHttpBase : PaymentsWebTestHost
{
    protected PaymentsHttpBase() : base(kestrel: true)
    {
        Receive.Receive(Arg.Any<IReceivePayment.Command>()).Returns(call =>
        {
            var command = call.Arg<IReceivePayment.Command>();
            if (!command.Amount.IsPositive)
            {
                throw new InvalidPayment("The amount must be positive, got "
                    + command.Amount.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            return PaymentFixtures.AwaitingLoan();
        });
        Get.Get(Arg.Any<IGetPayment.Query>()).Returns(call =>
        {
            var query = call.Arg<IGetPayment.Query>();
            if (query.Id.Value != PaymentFixtures.Payment)
            {
                throw new PaymentNotFound(query.Id.ToString());
            }

            return PaymentFixtures.CompletedWithRefund();
        });
    }
}
