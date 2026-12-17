import org.springframework.cloud.contract.spec.Contract

Contract.make {
    name 'get_payment'
    description 'a payment that was overpaid shows what the loan took and the refund of the excess'
    request {
        method GET()
        url '/v1/payments/33333333-3333-4333-8333-333333333333'
    }
    response {
        status OK()
        headers {
            contentType applicationJson()
        }
        body(
            id: '33333333-3333-4333-8333-333333333333',
            loanId: '0192f3a0-0000-7000-8000-000000000001',
            amount: [amount: '150.00', currency: 'EUR'],
            receivedOn: '2030-01-15',
            status: 'COMPLETED',
            applied: [amount: '100.00', currency: 'EUR'],
            excess: [amount: '50.00', currency: 'EUR'],
            refunds: [
                [
                    id: '44444444-4444-4444-8444-444444444444',
                    amount: [amount: '50.00', currency: 'EUR'],
                    cause: 'EXCESS',
                    status: 'ISSUED'
                ]
            ]
        )
    }
}
