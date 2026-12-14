# Question timing

| Difficulty | Standard window | Extended window |
| --- | ---: | ---: |
| Easy | 30 seconds | 60 seconds |
| Intermediate | 45 seconds | 90 seconds |
| Complex | 60 seconds | 120 seconds |

Each V3 question stores a standard window and allowed bounds. The administrator’s invitation and the participant’s pre-start choice determine the timing mode. Untimed accessibility mode keeps the presentation open for the valid participant session. The server calculates and persists the UTC deadline for each timed item.

The first successful language change for a current timed item in standard mode can add 10 seconds. The allowance is transactionally marked used on that presentation, and subsequent switches leave its deadline in place. Extended and untimed modes take precedence. Reply latency and timeout status inform coverage only.
