import org.springframework.cloud.contract.spec.Contract

// payments-service is the producer of POST /v1/payments (ADR-0025). Spec: contracts/openapi/payments-api.yaml
Contract.make {
    name 'receive_payment'
    description 'receiving a payment answers 202 with the payment, now waiting for loan-service'
    request {
        method POST()
        url '/v1/payments'
        headers {
            contentType applicationJson()
            header('Idempotency-Key', 'pay-key-1')
        }
        body(
            loanId: '0192f3a0-0000-7000-8000-000000000001',
            amount: [amount: '150.00', currency: 'EUR'],
            receivedOn: '2030-01-15'
        )
    }
    response {
        status ACCEPTED()
        headers {
            contentType applicationJson()
            header('Location', $(regex('/v1/payments/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}')))
        }
        body(
            id: '33333333-3333-4333-8333-333333333333',
            loanId: '0192f3a0-0000-7000-8000-000000000001',
            amount: [amount: '150.00', currency: 'EUR'],
            receivedOn: '2030-01-15',
            status: 'AWAITING_LOAN',
            refunds: []
        )
    }
}
