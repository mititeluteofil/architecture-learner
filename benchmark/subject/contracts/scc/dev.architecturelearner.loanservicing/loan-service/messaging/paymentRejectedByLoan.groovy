import org.springframework.cloud.contract.spec.Contract

// loan-service refuses a payment it cannot apply; payments-service then refunds it (ADR-0023).
Contract.make {
    description 'loan-service replies PaymentRejectedByLoan with reason NOT_FOUND for a loan it does not know'
    label 'paymentRejectedByLoan'
    name 'paymentRejectedByLoan'
    input {
        triggeredBy('paymentForUnknownLoan()')
    }
    outputMessage {
        sentTo 'loan.replies.v1'
        body(
                id: $(consumer('0190a1b2-0000-7000-8000-0000000000d3'),
                        producer(regex('[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}'))),
                type: 'loan.PaymentRejectedByLoan.v1',
                source: '/loan-service',
                subject: '0190a1b2-0000-7000-8000-0000000000c1',
                time: $(consumer('2026-03-01T10:00:01Z'),
                        producer(regex('[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9:.]+Z'))),
                dataschema: 'https://architecturelearner.dev/contracts/replies/loan/PaymentRejectedByLoan.v1.json',
                data: [
                        commandId: $(consumer('0190a1b2-0000-7000-8000-0000000000e1'),
                                producer(regex('[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}'))),
                        sagaId   : $(consumer('0190a1b2-0000-7000-8000-0000000000e2'),
                                producer(regex('[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}'))),
                        paymentId: $(consumer('0190a1b2-0000-7000-8000-0000000000b1'),
                                producer(regex('[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}'))),
                        loanId   : '0190a1b2-0000-7000-8000-0000000000c1',
                        reason   : 'NOT_FOUND'
                ]
        )
    }
}
