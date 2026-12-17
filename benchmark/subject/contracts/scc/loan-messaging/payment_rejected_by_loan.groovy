import org.springframework.cloud.contract.spec.Contract

// loan-service is the producer of loan.replies.v1. Schema: contracts/messages/PaymentRejectedByLoan.v1.json
Contract.make {
    label 'paymentRejectedByLoan'
    description 'loan-service refused a payment because the loan is closed; payments-service refunds all of it'
    input {
        triggeredBy('paymentRejectedByLoan()')
    }
    outputMessage {
        sentTo('loan.replies.v1')
        headers {
            header('ce_type', 'loan.PaymentRejectedByLoan.v1')
        }
        body(
            id: $(anyUuid()),
            type: 'loan.PaymentRejectedByLoan.v1',
            source: '/loan-service',
            subject: '0192f3a0-0000-7000-8000-000000000001',
            // What a consumer's stub emits must be a real instant, not just a string that matches the pattern.
            time: $(consumer('2030-01-15T10:00:00Z'),
                    producer(regex('^[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2}(\\.[0-9]+)?Z$'))),
            dataschema: 'contracts/messages/PaymentRejectedByLoan.v1.json',
            data: [
                sagaId   : '11111111-1111-4111-8111-111111111111',
                commandId: '22222222-2222-4222-8222-222222222222',
                paymentId: '33333333-3333-4333-8333-333333333333',
                loanId   : '0192f3a0-0000-7000-8000-000000000001',
                reason   : 'LOAN_CLOSED'
            ]
        )
    }
}
