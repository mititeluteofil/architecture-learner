import org.springframework.cloud.contract.spec.Contract

Contract.make {
    name 'get_payment_completed'
    description 'A payment that was applied, with the excess refunded'
    request {
        method GET()
        url '/v1/payments/0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5c'
    }
    response {
        status OK()
        headers {
            contentType applicationJson()
        }
        body(
                id: '0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5c',
                loanId: '0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b',
                amount: [amount: '400.00', currency: 'EUR'],
                receivedOn: '2030-01-10',
                status: 'COMPLETED',
                applied: [amount: '350.00', currency: 'EUR'],
                refunded: [amount: '50.00', currency: 'EUR']
        )
    }
}
