import org.springframework.cloud.contract.spec.Contract

// loan-service is the producer of loan.replies.v1 (ADR-0023, ADR-0025).
// Schema: contracts/messages/PaymentAppliedToLoan.v1.json
Contract.make {
    label 'paymentAppliedToLoan'
    description 'loan-service applied (part of) a payment and reports what was applied and the excess to refund'
    input {
        triggeredBy('paymentAppliedToLoan()')
    }
    outputMessage {
        sentTo('loan.replies.v1')
        headers {
            header('ce_type', 'loan.PaymentAppliedToLoan.v1')
        }
        body(
            id: $(anyUuid()),
            type: 'loan.PaymentAppliedToLoan.v1',
            source: '/loan-service',
            subject: '0192f3a0-0000-7000-8000-000000000001',
            // What a consumer's stub emits must be a real instant, not just a string that matches the pattern.
            time: $(consumer('2030-01-15T10:00:00Z'),
                    producer(regex('^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\\.[0-9]+)?Z$'))),
            dataschema: 'contracts/messages/PaymentAppliedToLoan.v1.json',
            data: [
                sagaId   : '11111111-1111-4111-8111-111111111111',
                commandId: '22222222-2222-4222-8222-222222222222',
                paymentId: '33333333-3333-4333-8333-333333333333',
                loanId   : '0192f3a0-0000-7000-8000-000000000001',
                applied  : [amount: '100', currency: 'EUR'],
                excess   : [amount: '50', currency: 'EUR'],
                on       : $(consumer('2030-01-15'), producer(regex('^[0-9]{4}-[0-9]{2}-[0-9]{2}$')))
            ]
        )
    }
}
