import org.springframework.cloud.contract.spec.Contract

Contract.make {
    name 'post_payment_negative_amount'
    description 'A negative amount is refused with a 422 Problem Details'
    request {
        method POST()
        url '/v1/payments'
        headers {
            contentType applicationJson()
            header 'Idempotency-Key': 'contract-key-2'
        }
        body(
                loanId: '0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b',
                amount: [amount: '-5.00', currency: 'EUR']
        )
    }
    response {
        status UNPROCESSABLE_ENTITY()
        headers {
            contentType 'application/problem+json'
        }
        body(
                type: '/problems/invalid-payment',
                title: 'Unprocessable Entity',
                status: 422,
                detail: $(anyNonBlankString()),
                code: 'invalid-payment'
        )
    }
}
