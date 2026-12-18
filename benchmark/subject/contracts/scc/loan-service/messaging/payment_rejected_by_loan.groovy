import org.springframework.cloud.contract.spec.Contract

// loan-service produces its reply on loan.replies.v1; payments-service consumes it.
Contract.make {
    name 'payment_rejected_by_loan'
    label 'paymentRejectedByLoan'
    description 'The loan refused the payment: nothing was applied, payments-service compensates'
    input {
        triggeredBy('paymentIsRejected()')
    }
    outputMessage {
        sentTo 'loan.replies.v1'
        body(
                id: $(anyUuid()),
                type: 'loan.PaymentRejectedByLoan.v1',
                source: '/loan-service',
                subject: $(anyUuid()),
                time: $(regex('[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9:.]+Z')),
                dataschema: 'https://schemas.loan-servicing.example/events/loan/PaymentRejectedByLoan.v1.json',
                data: [
                        sagaId: $(anyUuid()),
                        commandId: $(anyUuid()),
                        paymentId: $(anyUuid()),
                        loanId: $(anyUuid()),
                        reason: 'LOAN_CLOSED'
                ]
        )
    }
}
