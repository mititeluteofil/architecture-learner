import org.springframework.cloud.contract.spec.Contract

Contract.make {
    name 'get_payment_not_found'
    description 'an unknown payment is 404 with a problem body'
    request {
        method GET()
        url '/v1/payments/99999999-9999-4999-8999-999999999999'
    }
    response {
        status NOT_FOUND()
        headers {
            contentType('application/problem+json')
        }
        body(
            type: '/problems/payment-not-found',
            title: 'Payment not found',
            status: 404,
            code: 'payment-not-found',
            detail: $(regex('.+'))
        )
    }
}
