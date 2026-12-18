import org.springframework.cloud.contract.spec.Contract

// loan-service answers an ApplyPaymentToLoan command with how much of the payment it applied (ADR-0023).
Contract.make {
    description 'loan-service replies PaymentAppliedToLoan on loan.replies.v1 when it applied a payment'
    label 'paymentAppliedToLoan'
    name 'paymentAppliedToLoan'
    input {
        triggeredBy('paymentApplied()')
    }
    outputMessage {
        sentTo 'loan.replies.v1'
        body(
                id: $(consumer('0190a1b2-0000-7000-8000-0000000000d2'),
                        producer(regex('[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}'))),
                type: 'loan.PaymentAppliedToLoan.v1',
                source: '/loan-service',
                subject: $(consumer('0190a1b2-0000-7000-8000-0000000000c1'),
                        producer(regex('[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}'))),
                time: $(consumer('2026-03-01T10:00:01Z'),
                        producer(regex('[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9:.]+Z'))),
                dataschema: 'https://architecturelearner.dev/contracts/replies/loan/PaymentAppliedToLoan.v1.json',
                data: [
                        commandId: $(consumer('0190a1b2-0000-7000-8000-0000000000e1'),
                                producer(regex('[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}'))),
                        sagaId   : $(consumer('0190a1b2-0000-7000-8000-0000000000e2'),
                                producer(regex('[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}'))),
                        paymentId: $(consumer('0190a1b2-0000-7000-8000-0000000000b1'),
                                producer(regex('[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}'))),
                        loanId   : $(consumer('0190a1b2-0000-7000-8000-0000000000c1'),
                                producer(regex('[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}'))),
                        applied  : [amount: $(consumer('100.00'), producer(regex('-?[0-9]+(\\.[0-9]+)?'))), currency: 'EUR'],
                        excess   : [amount: $(consumer('0.00'), producer(regex('-?[0-9]+(\\.[0-9]+)?'))), currency: 'EUR']
                ]
        )
    }
}
