using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using LoanServicing.Payments.Application.Port.In;
using LoanServicing.Payments.Application.Port.Out;
using LoanServicing.Payments.Application.View;
using LoanServicing.Payments.Domain.Error;
using LoanServicing.Payments.Domain.Model;
using LoanServicing.Payments.Domain.Saga;

namespace LoanServicing.Payments.Application.Service;

/// <summary>Stores the payment, creates its saga and sends the command: one transaction, so nothing is half received.</summary>
public sealed class ReceivePaymentService : IReceivePayment
{
    private readonly IPaymentRepository _payments;
    private readonly ISagaRepository _sagas;
    private readonly IRefundRepository _refunds;
    private readonly SagaCoordinator _coordinator;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _clock;

    public ReceivePaymentService(
        IPaymentRepository payments, ISagaRepository sagas, IRefundRepository refunds, ISagaMessages messages,
        ISagaAlerts alerts, IUnitOfWork unitOfWork, TimeProvider clock, SagaPolicy policy)
    {
        _payments = payments;
        _sagas = sagas;
        _refunds = refunds;
        _coordinator = new SagaCoordinator(sagas, payments, refunds, messages, alerts, clock, policy);
        _unitOfWork = unitOfWork;
        _clock = clock;
    }

    public PaymentView Receive(IReceivePayment.Command command)
    {
        if (string.IsNullOrWhiteSpace(command.IdempotencyKey))
        {
            throw new InvalidPayment("An idempotency key is required");
        }

        if (!command.Amount.IsPositive)
        {
            throw new InvalidPayment(string.Create(CultureInfo.InvariantCulture,
                $"The amount must be positive, got {command.Amount.Amount}"));
        }

        var hash = Hash(command);
        return _unitOfWork.InTransaction(() =>
        {
            var existing = _payments.FindByIdempotencyKey(command.IdempotencyKey);
            if (existing is not null)
            {
                if (existing.RequestHash != hash)
                {
                    throw new IdempotencyConflict(command.IdempotencyKey);
                }

                return ViewOf(existing);
            }

            var payment = new Payment(PaymentId.NewId(), command.LoanId, command.Amount, command.ReceivedOn,
                command.IdempotencyKey, hash, _clock.GetUtcNow());
            _payments.Insert(payment);
            var saga = PaymentAllocationSaga.Begin(payment.Id, payment.LoanId, payment.Amount);
            _sagas.Insert(saga);
            saga = _coordinator.Apply(saga, new SagaInput.Start(_coordinator.Now()));
            return new PaymentView(payment, saga, []);
        });
    }

    private PaymentView ViewOf(Payment payment) =>
        new(payment,
            _sagas.FindByPaymentId(payment.Id)
                ?? throw new InvalidOperationException($"No saga for payment {payment.Id}"),
            _refunds.FindForPayment(payment.Id));

    private static string Hash(IReceivePayment.Command command)
    {
        var text = string.Create(CultureInfo.InvariantCulture,
            $"{command.LoanId}|{command.Amount.Amount}|{command.Amount.Currency.Code}|{command.ReceivedOn:yyyy-MM-dd}");
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
