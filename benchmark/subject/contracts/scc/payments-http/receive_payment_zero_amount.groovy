import org.springframework.cloud.contract.spec.Contract

Contract.make {
    name 'receive_payment_zero_amount'
    description 'a payment that is not positive is refused with 422 and a problem body'
    request {
        method POST()
        url '/v1/payments'
        headers {
            contentType applicationJson()
            header('Idempotency-Key', 'pay-key-zero')
        }
        body(
            loanId: '0192f3a0-0000-7000-8000-000000000001',
            amount: [amount: '0.00', currency: 'EUR'],
            receivedOn: '2030-01-15'
        )
    }
    response {
        status UNPROCESSABLE_ENTITY()
        headers {
            contentType('application/problem+json')
        }
        body(
            type: '/problems/unprocessable-payment',
            title: 'Unprocessable payment',
            status: 422,
            code: 'invalid-payment',
            detail: $(regex('.+'))
        )
    }
}
