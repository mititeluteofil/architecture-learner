import org.springframework.cloud.contract.spec.Contract

Contract.make {
    name 'get_payment_not_found'
    description 'An unknown payment is a 404 Problem Details with the stable code'
    request {
        method GET()
        url '/v1/payments/0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a99'
    }
    response {
        status NOT_FOUND()
        headers {
            contentType 'application/problem+json'
        }
        body(
                type: '/problems/payment-not-found',
                title: 'Not Found',
                status: 404,
                detail: $(anyNonBlankString()),
                code: 'payment-not-found'
        )
    }
}
