import org.springframework.cloud.contract.spec.Contract

Contract.make {
    description 'A payment for a loan is accepted: 202, a Location and the status of the saga'
    name 'shouldAcceptPayment'
    request {
        method POST()
        url '/v1/payments'
        headers {
            contentType applicationJson()
            header 'Idempotency-Key': '0190a1b2-0000-7000-8000-0000000000a1'
        }
        body(
                loanId: '0190a1b2-0000-7000-8000-0000000000c1',
                amount: [amount: '100.00', currency: 'EUR'],
                receivedOn: '2026-03-01'
        )
    }
    response {
        status ACCEPTED()
        headers {
            contentType applicationJson()
            header 'Location': value(consumer('http://localhost/v1/payments/0190a1b2-0000-7000-8000-0000000000b1'),
                    producer(regex('http://localhost/v1/payments/[0-9a-f-]{36}')))
        }
        body(
                paymentId: '0190a1b2-0000-7000-8000-0000000000b1',
                loanId: '0190a1b2-0000-7000-8000-0000000000c1',
                amount: [amount: '100.00', currency: 'EUR'],
                receivedOn: '2026-03-01',
                status: 'AWAITING_LOAN'
        )
        bodyMatchers {
            jsonPath('$.paymentId', byRegex('[0-9a-f-]{36}'))
        }
    }
}
