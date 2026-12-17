import org.springframework.cloud.contract.spec.Contract

Contract.make {
    description 'A known payment is returned with its saga status'
    name 'shouldReturnPayment'
    request {
        method GET()
        url '/v1/payments/0190a1b2-0000-7000-8000-0000000000b2'
    }
    response {
        status OK()
        headers {
            contentType applicationJson()
        }
        body(
                paymentId: '0190a1b2-0000-7000-8000-0000000000b2',
                loanId: '0190a1b2-0000-7000-8000-0000000000c1',
                amount: [amount: '100.00', currency: 'EUR'],
                receivedOn: '2026-03-01',
                status: 'COMPLETED'
        )
    }
}
