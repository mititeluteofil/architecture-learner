import org.springframework.cloud.contract.spec.Contract

Contract.make {
    description 'An unknown payment is a 404 payment-not-found problem'
    name 'shouldReturn404ForUnknownPayment'
    request {
        method GET()
        url '/v1/payments/0190a1b2-0000-7000-8000-0000000000ff'
    }
    response {
        status NOT_FOUND()
        headers {
            contentType 'application/problem+json'
        }
        body(
                type: '/problems/payment-not-found',
                code: 'payment-not-found',
                status: 404
        )
    }
}
