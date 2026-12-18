import org.springframework.cloud.contract.spec.Contract

// payments-service is the producer of loan.commands.v1 (ADR-0023, ADR-0025).
// Schema: contracts/messages/ApplyPaymentToLoan.v1.json
// The envelope id is the command id: a resend is the same message, so loan-service's inbox drops it.
Contract.make {
    label 'applyPaymentToLoan'
    description 'payments-service asks loan-service to apply a received payment to a loan'
    input {
        triggeredBy('applyPaymentToLoan()')
    }
    outputMessage {
        sentTo('loan.commands.v1')
        headers {
            header('ce_type', 'payment.ApplyPaymentToLoan.v1')
        }
        body(
            id: '22222222-2222-4222-8222-222222222222',
            type: 'payment.ApplyPaymentToLoan.v1',
            source: '/payments-service',
            subject: '0192f3a0-0000-7000-8000-000000000001',
            // What a consumer's stub emits must be a real instant, not just a string that matches the pattern.
            time: $(consumer('2030-01-15T10:00:00Z'),
                    producer(regex('^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\\.[0-9]+)?Z$'))),
            dataschema: 'contracts/messages/ApplyPaymentToLoan.v1.json',
            data: [
                sagaId    : '11111111-1111-4111-8111-111111111111',
                commandId : '22222222-2222-4222-8222-222222222222',
                paymentId : '33333333-3333-4333-8333-333333333333',
                loanId    : '0192f3a0-0000-7000-8000-000000000001',
                amount    : [amount: '150', currency: 'EUR'],
                receivedOn: '2030-01-15'
            ]
        )
    }
}
