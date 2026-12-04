# Diagrams

```mermaid
flowchart LR
    A[Start] -->|review| B{Approved?}
    B -->|yes| C[(Archive)]
    B -.->|no| D[Revise]
    style A fill:#dbeafe,stroke:#1d4ed8
```

```timeline
title Fixed delivery plan
section Planning
    Review :review, 2025-01-01, 2d
    Delivery :delivery, 2025-01-03, 3d
```

----

# Signature fields

```signatures
## Approval

| Field | Manager | Director |
|-------|---------|----------|
| **Name** | ... | A. Example |
| **Signature** | ... | ... |
| **Date** | ... | 2025-01-06 |
```

End of synthetic document.
