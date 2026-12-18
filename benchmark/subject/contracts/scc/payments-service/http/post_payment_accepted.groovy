import org.springframework.cloud.contract.spec.Contract

Contract.make {
    name 'post_payment_accepted'
    description 'A payment is accepted: 202, a Location and the payment while it is being applied to the loan'
    request {
        method POST()
        url '/v1/payments'
        headers {
            contentType applicationJson()
            header 'Idempotency-Key': 'contract-key-1'
        }
        body(
                loanId: '0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b',
                amount: [amount: '400.00', currency: 'EUR'],
                receivedOn: '2030-01-10'
        )
    }
    response {
        status ACCEPTED()
        headers {
            contentType applicationJson()
            header 'Location': $(producer(regex('/v1/payments/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}')),
                    consumer('/v1/payments/0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5c'))
        }
        body(
                id: $(anyUuid()),
                loanId: '0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b',
                amount: [amount: '400.00', currency: 'EUR'],
                receivedOn: '2030-01-10',
                status: 'AWAITING_LOAN'
        )
    }
}
