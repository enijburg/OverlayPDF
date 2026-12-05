# Example report

## Introduction

This example demonstrates an editable Markdown report. See [reference](xref:approval) for the approval section.

## Delivery

| Item | Status |
| --- | --- |
| Configuration | Complete |
| Review | Planned |

```mermaid
sequenceDiagram
participant A as Author
participant R as Reviewer
A->>R: Submit report
R-->>A: Review result
```

----

## Approval

```digital-signatures
### Sign-off

| Field | Reviewer |
| --- | --- |
| Name | ... |
| Signature | ... |
| Date | ... |
```
