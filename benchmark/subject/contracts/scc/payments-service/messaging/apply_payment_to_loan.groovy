import org.springframework.cloud.contract.spec.Contract

// payments-service produces the saga's command on loan.commands.v1; loan-service consumes it.
// The envelope is the CloudEvents-attribute shape of ADR-0021. A resend repeats commandId and not the envelope id.
Contract.make {
    name 'apply_payment_to_loan'
    label 'applyPaymentToLoan'
    description 'A payment was received: the saga tells the loan to apply it'
    input {
        triggeredBy('paymentIsReceived()')
    }
    outputMessage {
        sentTo 'loan.commands.v1'
        body(
                id: $(anyUuid()),
                type: 'payments.ApplyPaymentToLoan.v1',
                source: '/payments-service',
                subject: '0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b',
                time: $(regex('[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9:.]+Z')),
                dataschema: 'https://schemas.loan-servicing.example/events/payments/ApplyPaymentToLoan.v1.json',
                data: [
                        sagaId: $(anyUuid()),
                        commandId: $(anyUuid()),
                        paymentId: $(anyUuid()),
                        loanId: '0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b',
                        amount: [amount: '400.00', currency: 'EUR'],
                        receivedOn: '2030-01-10'
                ]
        )
    }
}
