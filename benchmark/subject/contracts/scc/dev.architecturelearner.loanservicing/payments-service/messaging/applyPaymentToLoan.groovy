import org.springframework.cloud.contract.spec.Contract

// payments-service tells loan-service to apply a payment (ADR-0023). The whole CloudEvents-style envelope is the
// message body (ADR-0021); `commandId` is what loan-service dedupes on.
Contract.make {
    description 'payments-service sends ApplyPaymentToLoan on loan.commands.v1 when a payment is received'
    label 'applyPaymentToLoan'
    name 'applyPaymentToLoan'
    input {
        triggeredBy('paymentReceived()')
    }
    outputMessage {
        sentTo 'loan.commands.v1'
        body(
                id: $(consumer('0190a1b2-0000-7000-8000-0000000000d1'),
                        producer(regex('[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}'))),
                type: 'loan.ApplyPaymentToLoan.v1',
                source: '/payments-service',
                subject: '0190a1b2-0000-7000-8000-0000000000c1',
                time: $(consumer('2026-03-01T10:00:00Z'),
                        producer(regex('[0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9:.]+Z'))),
                dataschema: 'https://architecturelearner.dev/contracts/commands/loan/ApplyPaymentToLoan.v1.json',
                data: [
                        commandId : $(consumer('0190a1b2-0000-7000-8000-0000000000e1'),
                                producer(regex('[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}'))),
                        sagaId    : $(consumer('0190a1b2-0000-7000-8000-0000000000e2'),
                                producer(regex('[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}'))),
                        paymentId : $(consumer('0190a1b2-0000-7000-8000-0000000000b1'),
                                producer(regex('[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}'))),
                        loanId    : '0190a1b2-0000-7000-8000-0000000000c1',
                        amount    : [amount: '100.00', currency: 'EUR'],
                        receivedOn: '2026-03-01'
                ]
        )
    }
}
