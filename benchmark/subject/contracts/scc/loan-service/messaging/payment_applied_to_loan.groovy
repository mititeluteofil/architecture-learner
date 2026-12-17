import org.springframework.cloud.contract.spec.Contract

// loan-service produces its reply on loan.replies.v1; payments-service consumes it.
Contract.make {
    name 'payment_applied_to_loan'
    label 'paymentAppliedToLoan'
    description 'The loan applied the payment; excess is what it could not take'
    input {
        triggeredBy('paymentIsAppliedWithExcess()')
    }
    outputMessage {
        sentTo 'loan.replies.v1'
        body(
                id: $(anyUuid()),
                type: 'loan.PaymentAppliedToLoan.v1',
                source: '/loan-service',
                subject: $(anyUuid()),
                time: $(regex('[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9:.]+Z')),
                dataschema: 'https://schemas.loan-servicing.example/events/loan/PaymentAppliedToLoan.v1.json',
                data: [
                        sagaId: $(anyUuid()),
                        commandId: $(anyUuid()),
                        paymentId: $(anyUuid()),
                        loanId: $(anyUuid()),
                        applied: [amount: $(consumer('350.00'), producer(regex('[0-9]+\\.[0-9]{2}'))), currency: 'EUR'],
                        excess: [amount: $(consumer('50.00'), producer(regex('[0-9]+\\.[0-9]{2}'))), currency: 'EUR']
                ]
        )
    }
}
