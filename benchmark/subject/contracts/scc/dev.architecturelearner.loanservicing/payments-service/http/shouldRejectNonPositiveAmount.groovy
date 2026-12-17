import org.springframework.cloud.contract.spec.Contract

Contract.make {
    description 'A payment that is not positive is refused with 422 and the invalid-amount problem'
    name 'shouldRejectNonPositiveAmount'
    request {
        method POST()
        url '/v1/payments'
        headers {
            contentType applicationJson()
            header 'Idempotency-Key': '0190a1b2-0000-7000-8000-0000000000a2'
        }
        body(
                loanId: '0190a1b2-0000-7000-8000-0000000000c1',
                amount: [amount: '0.00', currency: 'EUR'],
                receivedOn: '2026-03-01'
        )
    }
    response {
        status UNPROCESSABLE_ENTITY()
        headers {
            contentType 'application/problem+json'
        }
        body(
                type: '/problems/invalid-amount',
                code: 'invalid-amount',
                status: 422
        )
        bodyMatchers {
            jsonPath('$.type', byEquality())
            jsonPath('$.code', byEquality())
        }
    }
}
